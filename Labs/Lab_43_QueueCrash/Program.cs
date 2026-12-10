using System.Reflection;
using FurkanTural_Labs_Application.Diagnostics;
using FurkanTural_Labs_Persistence.Registration;
using Lab_43_QueueCrash;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

const int IsSayisi = 10;

var baslangic = new DateTime(2026, 1, 1, 12, 0, 0);
var kiraSuresi = TimeSpan.FromSeconds(30);
var kiraDolduktanSonra = baslangic + kiraSuresi + TimeSpan.FromSeconds(1);

var assembly = Assembly.GetExecutingAssembly();
await using var provider = await LabsHost.StartAsync(assembly);

var connectionString = LabsHost.BuildConfiguration(assembly)
    .GetConnectionString(PersistenceServiceRegistration.ConnectionName)!;
var kurulum = new DbContextOptionsBuilder<KuyrukContext>().UseSqlServer(connectionString).Options;

try
{
    var report = new LabReport(
        title: "Lab_43 — Tablo kuyruğu: işi alan işçi ölünce kaç iş takılı kalıyor",
        claim: $"Bir tabloda {IsSayisi} bekleyen iş var. İlk işçi 1 numaralı işi sahipleniyor ve bitirmeden ölüyor. " +
               "Ardından ikinci işçi kuyrukta alabildiği her işi alıp bitiriyor. Değişen şey sahiplenmenin yolu. " +
               "Ölçülen şey sonunda bitmemiş kalan iş sayısı.",
        metric: "Takılı iş");

    await report.MeasureAsync(
        "1) Durum sütunu (Isleniyor kaydedildi), işçi öldü",
        Expectation.Exactly(1),
        async () =>
        {
            await TabloyuKurAsync();
            await using (var olen = new KuyrukContext(kurulum))
                Beklenen(await KosulluSahiplenAsync(olen), 1);

            var islenen = await BosaltAsync(db => KosulluSahiplenAsync(db));
            Islenen(islenen, Enumerable.Range(2, IsSayisi - 1));
            return await TakiliSayAsync();
        },
        note: "Sahiplenme kaydedildi ve işçi öldü. 1 numaralı iş Isleniyor durumunda kaldı; ikinci işçi yalnızca " +
              "bekleyen işlere baktığı için onu hiç almadı.");

    await report.MeasureAsync(
        "2) Kilit transaction içinde (UPDLOCK + READPAST), işçi öldü",
        Expectation.Exactly(0),
        async () =>
        {
            await TabloyuKurAsync();
            await using (var olen = new KuyrukContext(kurulum))
            {
                await olen.Database.BeginTransactionAsync();
                Beklenen(await KilitliSahiplenAsync(olen), 1);
            }

            await using (var db = new KuyrukContext(kurulum))
            {
                var durum = await db.Isler.Where(x => x.Id == 1).Select(x => x.Durum).SingleAsync();
                if (durum != Durumlar.Bekliyor)
                    throw new InvalidOperationException($"Ölen işçinin işi geri alınmadı: durum {durum}.");
            }

            var islenen = await BosaltAsync(async db =>
            {
                await db.Database.BeginTransactionAsync();
                var id = await KilitliSahiplenAsync(db);
                if (id is null)
                    await db.Database.RollbackTransactionAsync();
                return id;
            }, transactionIcinde: true);
            Islenen(islenen, Enumerable.Range(1, IsSayisi));
            return await TakiliSayAsync();
        },
        note: "İşçi transaction'ı kaydetmeden öldü; context kapanırken transaction geri alındı ve 1 numaralı iş " +
              "yeniden bekliyor oldu. İkinci işçi on işin onunu da bitirdi.");

    await report.MeasureAsync(
        "3) Kira süresi (30 sn), işçi öldü",
        Expectation.Exactly(0),
        async () =>
        {
            await TabloyuKurAsync();
            await using (var olen = new KuyrukContext(kurulum))
                Beklenen(await KirayaVerAsync(olen, baslangic), 1);

            var ilkGecis = await BosaltAsync(db => KirayaVerAsync(db, baslangic));
            Islenen(ilkGecis, Enumerable.Range(2, IsSayisi - 1));
            if (await TakiliSayAsync() != 1)
                throw new InvalidOperationException("Kira dolmadan önce 1 iş bitmemiş kalmalıydı.");

            var ikinciGecis = await BosaltAsync(db => KirayaVerAsync(db, kiraDolduktanSonra));
            Islenen(ikinciGecis, [1]);
            return await TakiliSayAsync();
        },
        note: "Kira dolmadan ikinci işçi 1 numaralı işe dokunmadı ve iş 30 saniye bekledi. Kira dolunca iş yeniden " +
              "alınabilir oldu ve bitirildi.");

    await report.MeasureAsync(
        "4) Kira süresi (30 sn), işçi ölmedi, yavaşladı",
        Expectation.Exactly(0),
        async () =>
        {
            await TabloyuKurAsync();
            await using var yavas = new KuyrukContext(kurulum);
            Beklenen(await KirayaVerAsync(yavas, baslangic), 1);

            var islenen = await BosaltAsync(db => KirayaVerAsync(db, kiraDolduktanSonra));
            Islenen(islenen, Enumerable.Range(1, IsSayisi));

            islenen.Add(1);
            await BitirAsync(yavas, 1);

            if (islenen.Count(x => x == 1) != 2)
                throw new InvalidOperationException("1 numaralı iş iki kez işlenmeliydi.");
            return await TakiliSayAsync();
        },
        note: "İlk işçi ölmedi, yalnızca kirası dolana kadar bitiremedi. İkinci işçi işi yeniden aldı ve bitirdi; " +
              "ilk işçi de sonra bitirdi. Takılı iş yok, ama 1 numaralı iş 2 kez işlendi.");

    return report.Print();
}
finally
{
    await using var db = new KuyrukContext(kurulum);
    await db.Database.ExecuteSqlRawAsync(KuyrukContext.KaldirSql);
}

async Task<List<int>> BosaltAsync(Func<KuyrukContext, Task<int?>> sahiplen, bool transactionIcinde = false)
{
    var islenen = new List<int>();
    await using var db = new KuyrukContext(kurulum);

    while (await sahiplen(db) is int id)
    {
        islenen.Add(id);
        await BitirAsync(db, id);
        if (transactionIcinde)
            await db.Database.CommitTransactionAsync();
    }

    return islenen;
}

async Task<int> TakiliSayAsync()
{
    await using var db = new KuyrukContext(kurulum);
    return await db.Isler.CountAsync(x => x.Durum != Durumlar.Bitti);
}

async Task TabloyuKurAsync()
{
    await using var db = new KuyrukContext(kurulum);
    await db.Database.ExecuteSqlRawAsync(KuyrukContext.OlusturSql);
    db.Isler.AddRange(Enumerable.Range(1, IsSayisi).Select(_ => new Is { Durum = Durumlar.Bekliyor }));
    await db.SaveChangesAsync();
}

async Task<int?> KirayaVerAsync(KuyrukContext db, DateTime simdi)
    => (await db.Database.SqlQueryRaw<int>(
            KuyrukContext.KirayaVerSql,
            new SqlParameter("@simdi", simdi),
            new SqlParameter("@bitis", simdi + kiraSuresi))
        .ToListAsync()).Cast<int?>().SingleOrDefault();

static async Task<int?> KilitliSahiplenAsync(KuyrukContext db)
{
    var id = (await db.Database.SqlQueryRaw<int>(KuyrukContext.KilitliOkuSql).ToListAsync()).Cast<int?>().SingleOrDefault();
    if (id is not null)
        await db.Isler.Where(x => x.Id == id).ExecuteUpdateAsync(s => s.SetProperty(x => x.Durum, Durumlar.Isleniyor));
    return id;
}

static async Task<int?> KosulluSahiplenAsync(KuyrukContext db)
{
    var aday = await db.Isler.AsNoTracking()
        .Where(x => x.Durum == Durumlar.Bekliyor)
        .OrderBy(x => x.Id)
        .Select(x => (int?)x.Id)
        .FirstOrDefaultAsync();

    if (aday is null)
        return null;

    var guncellenen = await db.Isler
        .Where(x => x.Id == aday && x.Durum == Durumlar.Bekliyor)
        .ExecuteUpdateAsync(s => s.SetProperty(x => x.Durum, Durumlar.Isleniyor));

    return guncellenen == 1 ? aday : null;
}

static Task BitirAsync(KuyrukContext db, int id)
    => db.Isler.Where(x => x.Id == id).ExecuteUpdateAsync(s => s
        .SetProperty(x => x.Durum, Durumlar.Bitti)
        .SetProperty(x => x.KiraBitis, (DateTime?)null));

static void Beklenen(int? alinan, int beklenen)
{
    if (alinan != beklenen)
        throw new InvalidOperationException($"İlk işçi {alinan?.ToString() ?? "hiçbir"} numaralı işi aldı, {beklenen} bekleniyordu.");
}

static void Islenen(List<int> islenen, IEnumerable<int> beklenen)
{
    if (!islenen.SequenceEqual(beklenen))
        throw new InvalidOperationException($"İkinci işçi {string.Join(", ", islenen)} numaralı işleri işledi.");
}
