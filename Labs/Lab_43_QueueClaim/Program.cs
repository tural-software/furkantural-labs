using System.Collections.Concurrent;
using System.Reflection;
using FurkanTural_Labs_Application.Diagnostics;
using FurkanTural_Labs_Persistence.Registration;
using Lab_43_QueueClaim;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

const int IsSayisi = 100;
const int IsciSayisi = 4;

var assembly = Assembly.GetExecutingAssembly();
await using var provider = await LabsHost.StartAsync(assembly);

var connectionString = LabsHost.BuildConfiguration(assembly)
    .GetConnectionString(PersistenceServiceRegistration.ConnectionName)!;
var kurulum = new DbContextOptionsBuilder<KuyrukContext>().UseSqlServer(connectionString).Options;

try
{
    var report = new LabReport(
        title: "Lab_43 — Tablo kuyruğu: dört işçi aynı işi kaç kez işliyor",
        claim: $"Bir tabloda {IsSayisi} bekleyen iş var ve {IsciSayisi} işçi aynı anda çalışıyor. Her turda işçiler " +
               "sıradaki işi birbiri ardına okuyor, hepsi okuyana kadar bekliyor, sonra sahiplenip işliyor. Bu sıralama " +
               "üretimde ara sıra olan en kötü durumu her turda zorluyor. Değişen şey sahiplenmenin yolu. Ölçülen şey " +
               "işlerin birden fazla işlenme sayısı.",
        metric: "Fazla işleme");

    await report.MeasureAsync(
        "1) Oku, sonra güncelle (LINQ + SaveChanges)",
        Expectation.Exactly((IsciSayisi - 1) * IsSayisi),
        () => OlcAsync(new Yol(
            Oku: async db => (await db.Isler
                .Where(x => x.Durum == Durumlar.Bekliyor)
                .OrderBy(x => x.Id)
                .FirstOrDefaultAsync())?.Id,
            Sahiplen: async (db, id) =>
            {
                db.Isler.Local.Single(x => x.Id == id).Durum = Durumlar.Isleniyor;
                await db.SaveChangesAsync();
                return true;
            },
            Bitir: async (db, id) =>
            {
                db.Isler.Local.Single(x => x.Id == id).Durum = Durumlar.Bitti;
                await db.SaveChangesAsync();
                db.ChangeTracker.Clear();
            }),
            beklenenTur: IsSayisi, beklenenKaybeden: 0),
        note: "Dört işçi de aynı bekleyen işi okudu ve dördü de güncelledi: her iş 4 kez işlendi, 100 turda 300 fazla işleme.");

    await report.MeasureAsync(
        "2) UPDLOCK + READPAST, transaction yok",
        Expectation.Exactly((IsciSayisi - 1) * IsSayisi),
        () => OlcAsync(new Yol(
            Oku: db => KilitliOkuAsync(db),
            Sahiplen: async (db, id) =>
            {
                await DurumYazAsync(db, id, Durumlar.Isleniyor);
                return true;
            },
            Bitir: (db, id) => DurumYazAsync(db, id, Durumlar.Bitti)),
            beklenenTur: IsSayisi, beklenenKaybeden: 0),
        note: "İpuçları yazıldı ama transaction yok: kilit SELECT bitince bırakıldı ve sonraki işçi aynı satırı " +
              "kilitsiz buldu. Sonuç 1 ile aynı.");

    await report.MeasureAsync(
        "3) Koşullu güncelleme (WHERE Durum = Bekliyor)",
        Expectation.Exactly(0),
        () => OlcAsync(new Yol(
            Oku: db => db.Isler.AsNoTracking()
                .Where(x => x.Durum == Durumlar.Bekliyor)
                .OrderBy(x => x.Id)
                .Select(x => (int?)x.Id)
                .FirstOrDefaultAsync(),
            Sahiplen: async (db, id) => await db.Isler
                .Where(x => x.Id == id && x.Durum == Durumlar.Bekliyor)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.Durum, Durumlar.Isleniyor)) == 1,
            Bitir: (db, id) => DurumYazAsync(db, id, Durumlar.Bitti)),
            beklenenTur: IsSayisi, beklenenKaybeden: (IsciSayisi - 1) * IsSayisi),
        note: "Dördü yine aynı işi okudu, ama güncellemeyi yalnızca biri yapabildi; diğer üçünün UPDATE'i 0 satır " +
              "döndürdü. Fazla işleme yok, ama 100 turda 300 sahiplenme denemesi boşa gitti.");

    await report.MeasureAsync(
        "4) UPDLOCK + READPAST, transaction içinde",
        Expectation.Exactly(0),
        () => OlcAsync(new Yol(
            Oku: async db =>
            {
                await db.Database.BeginTransactionAsync();
                return await KilitliOkuAsync(db);
            },
            Sahiplen: async (db, id) =>
            {
                await DurumYazAsync(db, id, Durumlar.Isleniyor);
                return true;
            },
            Bitir: async (db, id) =>
            {
                await DurumYazAsync(db, id, Durumlar.Bitti);
                await db.Database.CommitTransactionAsync();
            },
            Vazgec: db => db.Database.RollbackTransactionAsync()),
            beklenenTur: IsSayisi / IsciSayisi, beklenenKaybeden: 0),
        note: "Kilit transaction bitene kadar tutuldu; READPAST sayesinde sonraki işçi kilitli satırı atlayıp bir " +
              "sonrakini aldı. Her turda 4 farklı iş: 25 tur, fazla işleme yok.");

    await report.MeasureAsync(
        "5) Tek cümlede sahiplenme (UPDATE ... OUTPUT)",
        Expectation.Exactly(0),
        () => OlcAsync(new Yol(
            Oku: async db => (await db.Database.SqlQueryRaw<int>(KuyrukContext.TekCumledeSahiplenSql).ToListAsync())
                .Cast<int?>().SingleOrDefault(),
            Sahiplen: (_, _) => Task.FromResult(true),
            Bitir: (db, id) => DurumYazAsync(db, id, Durumlar.Bitti)),
            beklenenTur: IsSayisi / IsciSayisi, beklenenKaybeden: 0),
        note: "Okuma ile sahiplenme tek cümle: satır seçildiği anda Isleniyor oldu ve hangi satırın alındığı OUTPUT " +
              "ile döndü. Ayrı bir transaction gerekmedi: 25 tur, fazla işleme yok.");

    return report.Print();
}
finally
{
    await using var db = new KuyrukContext(kurulum);
    await db.Database.ExecuteSqlRawAsync(KuyrukContext.KaldirSql);
}

async Task<int> OlcAsync(Yol yol, int beklenenTur, int beklenenKaybeden)
{
    await TabloyuKurAsync();

    var islenen = new ConcurrentBag<int>();
    var kaybeden = new int[1];
    var engel = new Engel(IsciSayisi);
    using var okumaSirasi = new SemaphoreSlim(1, 1);

    var isciler = Enumerable.Range(0, IsciSayisi)
        .Select(_ => Task.Run(() => IsciAsync(yol, engel, okumaSirasi, islenen, kaybeden)))
        .ToArray();

    await Task.WhenAll(isciler).WaitAsync(TimeSpan.FromSeconds(60));

    var tur = engel.Acilis / 2;
    if (tur != beklenenTur)
        throw new InvalidOperationException($"{tur} tur sürdü, {beklenenTur} bekleniyordu.");
    if (kaybeden[0] != beklenenKaybeden)
        throw new InvalidOperationException($"{kaybeden[0]} sahiplenme boşa gitti, {beklenenKaybeden} bekleniyordu.");
    if (islenen.Distinct().Count() != IsSayisi)
        throw new InvalidOperationException($"{islenen.Distinct().Count()} farklı iş işlendi, {IsSayisi} bekleniyordu.");

    await using (var db = new KuyrukContext(kurulum))
    {
        var bitmeyen = await db.Isler.CountAsync(x => x.Durum != Durumlar.Bitti);
        if (bitmeyen != 0)
            throw new InvalidOperationException($"{bitmeyen} iş bitmemiş kaldı.");
    }

    return islenen.Count - IsSayisi;
}

async Task IsciAsync(Yol yol, Engel engel, SemaphoreSlim okumaSirasi, ConcurrentBag<int> islenen, int[] kaybeden)
{
    await using var db = new KuyrukContext(kurulum);

    while (true)
    {
        int? id;
        await okumaSirasi.WaitAsync();
        try
        {
            id = await yol.Oku(db);
        }
        finally
        {
            okumaSirasi.Release();
        }

        if (id is null)
        {
            if (yol.Vazgec is not null)
                await yol.Vazgec(db);
            engel.Ayril();
            return;
        }

        await engel.BekleAsync();

        if (await yol.Sahiplen(db, id.Value))
        {
            islenen.Add(id.Value);
            await yol.Bitir(db, id.Value);
        }
        else
        {
            Interlocked.Increment(ref kaybeden[0]);
        }

        await engel.BekleAsync();
    }
}

async Task TabloyuKurAsync()
{
    await using var db = new KuyrukContext(kurulum);
    await db.Database.ExecuteSqlRawAsync(KuyrukContext.OlusturSql);
    db.Isler.AddRange(Enumerable.Range(1, IsSayisi).Select(_ => new Is { Durum = Durumlar.Bekliyor }));
    await db.SaveChangesAsync();
}

static async Task<int?> KilitliOkuAsync(KuyrukContext db)
    => (await db.Database.SqlQueryRaw<int>(KuyrukContext.KilitliOkuSql).ToListAsync()).Cast<int?>().SingleOrDefault();

static Task DurumYazAsync(KuyrukContext db, int id, byte durum)
    => db.Isler.Where(x => x.Id == id).ExecuteUpdateAsync(s => s.SetProperty(x => x.Durum, durum));

internal sealed record Yol(
    Func<KuyrukContext, Task<int?>> Oku,
    Func<KuyrukContext, int, Task<bool>> Sahiplen,
    Func<KuyrukContext, int, Task> Bitir,
    Func<KuyrukContext, Task>? Vazgec = null);
