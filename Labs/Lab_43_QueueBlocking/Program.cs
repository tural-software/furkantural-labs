using System.Reflection;
using FurkanTural_Labs_Application.Diagnostics;
using FurkanTural_Labs_Persistence.Registration;
using Lab_43_QueueBlocking;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

const int IsSayisi = 10;
const int RakipSayisi = 3;
const int KilitBeklemeMs = 2_000;
const int KilitZamanAsimiHatasi = 1222;

var assembly = Assembly.GetExecutingAssembly();
await using var provider = await LabsHost.StartAsync(assembly);

var connectionString = LabsHost.BuildConfiguration(assembly)
    .GetConnectionString(PersistenceServiceRegistration.ConnectionName)!;
var havuzsuz = new SqlConnectionStringBuilder(connectionString) { Pooling = false }.ConnectionString;
var kurulum = new DbContextOptionsBuilder<KuyrukContext>().UseSqlServer(havuzsuz).Options;

bool anlikGoruntu;
await using (var db = new KuyrukContext(kurulum))
    anlikGoruntu = await db.Database
        .SqlQueryRaw<bool>("SELECT is_read_committed_snapshot_on AS Value FROM sys.databases WHERE name = DB_NAME()")
        .SingleAsync();

try
{
    var report = new LabReport(
        title: "Lab_43 — Tablo kuyruğu: bir iş tutulurken kaç işçi kilitte bekliyor",
        claim: $"Bir tabloda {IsSayisi} bekleyen iş var. Bir işçi sıradaki işi sahipleniyor ve işini bitirmeden önce " +
               $"duruyor. Ardından {RakipSayisi} işçi aynı anda sıradaki işi istiyor; kilit bekleme süreleri " +
               $"{KilitBeklemeMs:N0} ms. Veritabanında READ_COMMITTED_SNAPSHOT {(anlikGoruntu ? "açık" : "kapalı")}. " +
               "Değişen şey sahiplenmenin yolu. Ölçülen şey kilit zaman aşımına düşen işçi sayısı.",
        metric: "Bekleyen işçi");

    await report.MeasureAsync(
        "1) UPDLOCK, transaction içinde",
        Expectation.Exactly(RakipSayisi),
        () => OlcAsync(db => IpucuylaSahiplenAsync(db, KuyrukContext.UpdlockSql), transactionTut: true, beklenenAlinan: 0),
        note: "Rakiplerin kilitli okuması tutulan işin kilidine çarptı ve orada bekledi; sıradaki işlere hiç " +
              "geçemediler. Üçü de zaman aşımına düştü.");

    await report.MeasureAsync(
        "2) UPDLOCK + READPAST, transaction içinde",
        Expectation.Exactly(0),
        () => OlcAsync(db => IpucuylaSahiplenAsync(db, KuyrukContext.UpdlockReadpastSql), transactionTut: true, beklenenAlinan: RakipSayisi),
        note: "READPAST kilitli satırı atladı: rakipler 2, 3 ve 4 numaralı işleri aldı, kimse beklemedi.");

    await report.MeasureAsync(
        "3) UPDATE ... OUTPUT + READPAST, transaction içinde",
        Expectation.Exactly(0),
        () => OlcAsync(db => TekCumledeSahiplenAsync(db), transactionTut: true, beklenenAlinan: RakipSayisi),
        note: "Tek cümlelik sahiplenme de aynı atlamayı yapıyor: üç rakip üç farklı iş aldı.");

    await report.MeasureAsync(
        "4) Koşullu güncelleme, transaction açık tutuldu",
        Expectation.Exactly(RakipSayisi),
        () => OlcAsync(db => KosulluSahiplenAsync(db), transactionTut: true, beklenenAlinan: 0),
        note: "Rakipler tutulan işi hâlâ bekliyor gördü ve onu güncellemeye çalıştı. UPDATE, işi tutan transaction'ın " +
              "kilidine çarptı: üçü de zaman aşımına düştü. İyimser yol, sahiplenme transaction'ı açık kaldıkça " +
              "kötümser yoldan daha iyi değil.");

    await report.MeasureAsync(
        "5) Koşullu güncelleme, sahiplenme hemen kaydedildi",
        Expectation.Exactly(0),
        () => OlcAsync(db => KosulluSahiplenAsync(db), transactionTut: false, beklenenAlinan: null),
        note: "İşi tutan işçi sahiplenmeyi kaydedip işini transaction dışında yapıyor; tutulan bir kilit yok. Rakipler " +
              "sıradaki işi gördü ve aralarında yarıştı: kazanan aldı, aynı işi okuyup geç kalanın UPDATE'i 0 satır " +
              "döndürdü. Kilitler yalnızca UPDATE cümlesi süresince tutuldu; kimse beklemedi.");

    return report.Print();
}
finally
{
    await using var db = new KuyrukContext(kurulum);
    await db.Database.ExecuteSqlRawAsync(KuyrukContext.KaldirSql);
}

async Task<int> OlcAsync(Func<KuyrukContext, Task<int?>> sahiplen, bool transactionTut, int? beklenenAlinan)
{
    await TabloyuKurAsync();

    await using var tutan = await AcAsync();
    if (transactionTut)
        await tutan.Database.BeginTransactionAsync();

    var tutulan = await sahiplen(tutan)
        ?? throw new InvalidOperationException("İşi tutacak işçi iş alamadı.");

    var sonuclar = await Task.WhenAll(Enumerable.Range(0, RakipSayisi).Select(_ => Task.Run(async () =>
    {
        await using var rakip = await AcAsync();
        if (transactionTut)
            await rakip.Database.BeginTransactionAsync();

        try
        {
            return (Bekledi: false, Id: await sahiplen(rakip));
        }
        catch (Exception e) when (KilitZamanAsimi(e))
        {
            return (Bekledi: true, Id: (int?)null);
        }
    }))).WaitAsync(TimeSpan.FromSeconds(30));

    if (transactionTut)
        await tutan.Database.RollbackTransactionAsync();

    var bekleyen = sonuclar.Count(s => s.Bekledi);
    var alinan = sonuclar.Where(s => s.Id is not null).Select(s => s.Id!.Value).ToList();

    if (alinan.Contains(tutulan))
        throw new InvalidOperationException($"Bir rakip tutulan {tutulan} numaralı işi aldı.");
    if (alinan.Distinct().Count() != alinan.Count)
        throw new InvalidOperationException("İki rakip aynı işi aldı.");
    if (beklenenAlinan is int tam ? alinan.Count != tam : alinan.Count < 1)
        throw new InvalidOperationException($"Rakipler {alinan.Count} iş aldı, {beklenenAlinan?.ToString() ?? "en az 1"} bekleniyordu.");
    if (beklenenAlinan == RakipSayisi && !alinan.Order().SequenceEqual(Enumerable.Range(tutulan + 1, RakipSayisi)))
        throw new InvalidOperationException($"Rakipler {string.Join(", ", alinan.Order())} numaralı işleri aldı; tutulan işten sonraki {RakipSayisi} iş bekleniyordu.");

    return bekleyen;
}

async Task<KuyrukContext> AcAsync()
{
    var db = new KuyrukContext(kurulum);
    await db.Database.OpenConnectionAsync();
    await db.Database.ExecuteSqlRawAsync($"SET LOCK_TIMEOUT {KilitBeklemeMs}");
    return db;
}

async Task TabloyuKurAsync()
{
    await using var db = new KuyrukContext(kurulum);
    await db.Database.ExecuteSqlRawAsync(KuyrukContext.OlusturSql);
    db.Isler.AddRange(Enumerable.Range(1, IsSayisi).Select(_ => new Is { Durum = Durumlar.Bekliyor }));
    await db.SaveChangesAsync();
}

static async Task<int?> IpucuylaSahiplenAsync(KuyrukContext db, string sql)
{
    var id = (await db.Database.SqlQueryRaw<int>(sql).ToListAsync()).Cast<int?>().SingleOrDefault();
    if (id is not null)
        await db.Isler.Where(x => x.Id == id).ExecuteUpdateAsync(s => s.SetProperty(x => x.Durum, Durumlar.Isleniyor));
    return id;
}

static async Task<int?> TekCumledeSahiplenAsync(KuyrukContext db)
    => (await db.Database.SqlQueryRaw<int>(KuyrukContext.TekCumledeSahiplenSql).ToListAsync()).Cast<int?>().SingleOrDefault();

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

static bool KilitZamanAsimi(Exception e)
{
    for (var x = e; x is not null; x = x.InnerException)
        if (x is SqlException sql && sql.Number == KilitZamanAsimiHatasi)
            return true;
    return false;
}
