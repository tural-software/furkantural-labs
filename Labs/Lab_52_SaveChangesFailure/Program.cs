using System.Reflection;
using FurkanTural_Labs_Application.Diagnostics;
using FurkanTural_Labs_Persistence.Registration;
using Lab_52_SaveChangesFailure;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

const int N = 100;
const int HataliSatir = 58;

var assembly = Assembly.GetExecutingAssembly();
await using var provider = await LabsHost.StartAsync(assembly);

var connectionString = LabsHost.BuildConfiguration(assembly)
    .GetConnectionString(PersistenceServiceRegistration.ConnectionName)!;

var komutlar = new KomutSayaci();
var transactionlar = new TransactionSayaci();
var varsayilan = new DbContextOptionsBuilder<KayitContext>().UseSqlServer(connectionString)
    .AddInterceptors(komutlar, transactionlar).Options;
var tekerTek = new DbContextOptionsBuilder<KayitContext>().UseSqlServer(connectionString, o => o.MaxBatchSize(1))
    .AddInterceptors(komutlar, transactionlar).Options;

await KosAsync(KayitContext.OlusturSql);

try
{
    var report = new LabReport(
        title: "Lab_52 — SaveChanges ve hata: 100 satırın 58.'si reddedildi, tabloda kaç satır kaldı",
        claim: "Her senaryo kendi SQL Server tablosuna 100 satır yazıyor. Kod sütununda benzersiz bir indeks var ve " +
               "58. satırın kodu tabloda önceden duruyor; o satırın INSERT'i reddediliyor. Değişen yalnızca SaveChanges'in " +
               "çağrılış biçimi. Ölçülen şey, yazma bittikten sonra tabloda kalan satır.",
        metric: "Kalan");

    await report.MeasureAsync(
        "1) Her satırdan sonra SaveChanges, hatada dur",
        Expectation.Exactly(57),
        () => YazAsync(varsayilan, HerSatirdaDurAsync, new(Hata: 1, Komut: 58, Transaction: 0, SonHataSatiri: 1, Added: 1), kalmali: i => i < HataliSatir),
        note: "İlk 57 satır kendi SaveChanges'iyle kalıcı oldu; 58.'de döngü durdu.");

    await report.MeasureAsync(
        "2) Her satırdan sonra SaveChanges, hatayı yakala ve devam et",
        Expectation.Exactly(57),
        () => YazAsync(varsayilan, (db, parti) => HerSatirdaDevamAsync(db, parti, izlemedenCikar: false), new(Hata: 43, Komut: 100, Transaction: 1, SonHataSatiri: 42, Added: 43),
            kalmali: i => i < HataliSatir),
        note: "Reddedilen satır değişiklik izleyicisinde Added olarak kaldı; sonraki her SaveChanges onu yeniden denedi ve " +
              "43 çağrının 43'ü düştü. 58'den sonraki 42 satırın hiçbiri yazılmadı.");

    await report.MeasureAsync(
        "3) Her satırdan sonra SaveChanges, hatada satırı izlemeden çıkar ve devam et",
        Expectation.Exactly(N - 1),
        () => YazAsync(varsayilan, (db, parti) => HerSatirdaDevamAsync(db, parti, izlemedenCikar: true), new(Hata: 1, Komut: 100, Transaction: 0, SonHataSatiri: 1, Added: 0),
            kalmali: i => i != HataliSatir),
        note: "Reddedilen satır izleyiciden çıkarılınca sonraki SaveChanges'ler yalnızca kendi satırlarını gönderdi.");

    await report.MeasureAsync(
        "4) 100 satır, tek SaveChanges",
        Expectation.Exactly(0),
        () => YazAsync(varsayilan, TekSeferdeAsync, new(Hata: 1, Komut: 2, Transaction: 1, SonHataSatiri: 42, Added: 100), kalmali: _ => false),
        note: "SaveChanges bir transaction açtı; 43–84'ü taşıyan ikinci komut düşünce birinci komutun yazdığı 42 satır " +
              "da geri alındı. Üçüncü komut gönderilmedi.");

    await report.MeasureAsync(
        "5) 25'lik parçalar, her parçadan sonra SaveChanges, hatada dur",
        Expectation.Exactly(50),
        () => YazAsync(varsayilan, (db, parti) => ParcaliAsync(db, parti, 25), new(Hata: 1, Komut: 3, Transaction: 0, SonHataSatiri: 25, Added: 25), kalmali: i => i <= 50),
        note: "İlk iki parça kalıcı oldu; 51–75 parçası 58. satır yüzünden bütünüyle geri alındı.");

    await report.MeasureAsync(
        "6) 100 satır, tek SaveChanges, AutoTransactionBehavior.Never",
        Expectation.Exactly(42),
        () => YazAsync(varsayilan, (db, parti) => TransactionsizAsync(db, parti), new(Hata: 1, Komut: 2, Transaction: 0, SonHataSatiri: 42, Added: 100), kalmali: i => i <= 42),
        note: "Transaction açılmadı. İlk komutun 42 satırı kalıcı oldu; 43–84'ü taşıyan ikinci komut tek bir deyim olarak " +
              "bütünüyle reddedildi, üçüncü komut hiç gönderilmedi.");

    await report.MeasureAsync(
        "7) 100 satır, tek SaveChanges, AutoTransactionBehavior.Never, MaxBatchSize(1)",
        Expectation.Exactly(57),
        () => YazAsync(tekerTek, (db, parti) => TransactionsizAsync(db, parti), new(Hata: 1, Komut: 58, Transaction: 0, SonHataSatiri: 1, Added: 100), kalmali: i => i < HataliSatir),
        note: "Her satır ayrı komutla gitti; 58. komut düşünce SaveChanges durdu ve önceki 57 satır tabloda kaldı.");

    return report.Print();
}
finally
{
    await KosAsync(KayitContext.KaldirSql);
}

async Task KosAsync(string komut)
{
    await using var db = new KayitContext(varsayilan);
    await db.Database.ExecuteSqlRawAsync(komut);
}

async Task<int> YazAsync(DbContextOptions<KayitContext> secenek, Func<KayitContext, Guid, Task<int>> yaz, Beklenen beklenen, Func<int, bool> kalmali)
{
    var parti = Guid.NewGuid();
    await using (var engel = new KayitContext(varsayilan))
    {
        engel.Add(new Kayit { Parti = Guid.Empty, Kod = Kod(parti, HataliSatir), Deger = -1 });
        await engel.SaveChangesAsync();
    }

    int hata;
    int added;
    SonHata.Satir = 0;
    komutlar.Baslat();
    transactionlar.Baslat();
    await using (var db = new KayitContext(secenek))
    {
        hata = await yaz(db, parti);
        added = db.ChangeTracker.Entries<Kayit>().Count(e => e.State == EntityState.Added);
    }
    komutlar.Durdur();
    transactionlar.Durdur();

    var gercek = new Beklenen(hata, komutlar.Komut, transactionlar.Transaction, SonHata.Satir, added);
    if (gercek != beklenen)
        throw new InvalidOperationException($"Beklenen {beklenen}, ölçülen {gercek}.");

    await using var kontrol = new KayitContext(varsayilan);
    var kalan = await kontrol.Set<Kayit>().Where(k => k.Parti == parti).Select(k => k.Deger).OrderBy(d => d).ToListAsync();
    var beklenenKalan = Enumerable.Range(1, N).Where(kalmali).ToList();
    if (!kalan.SequenceEqual(beklenenKalan))
        throw new InvalidOperationException(
            $"Kalan satırlar [{Ozet(kalan)}], beklenen [{Ozet(beklenenKalan)}].");

    return kalan.Count;
}

static async Task<int> HerSatirdaDurAsync(KayitContext db, Guid parti)
{
    for (var i = 1; i <= N; i++)
    {
        db.Add(Yeni(parti, i));
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex)
        {
            BenzersizlikHatasi(ex);
            return 1;
        }
    }

    return 0;
}

static async Task<int> HerSatirdaDevamAsync(KayitContext db, Guid parti, bool izlemedenCikar)
{
    var hata = 0;
    for (var i = 1; i <= N; i++)
    {
        var kayit = Yeni(parti, i);
        db.Add(kayit);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex)
        {
            BenzersizlikHatasi(ex);
            hata++;
            if (izlemedenCikar)
                db.Entry(kayit).State = EntityState.Detached;
        }
    }

    return hata;
}

static async Task<int> TekSeferdeAsync(KayitContext db, Guid parti)
{
    db.AddRange(Enumerable.Range(1, N).Select(i => Yeni(parti, i)));
    try
    {
        await db.SaveChangesAsync();
        return 0;
    }
    catch (DbUpdateException ex)
    {
        BenzersizlikHatasi(ex);
        return 1;
    }
}

static async Task<int> ParcaliAsync(KayitContext db, Guid parti, int boyut)
{
    foreach (var parca in Enumerable.Range(1, N).Chunk(boyut))
    {
        db.AddRange(parca.Select(i => Yeni(parti, i)));
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex)
        {
            BenzersizlikHatasi(ex);
            return 1;
        }
    }

    return 0;
}

static Task<int> TransactionsizAsync(KayitContext db, Guid parti)
{
    db.Database.AutoTransactionBehavior = AutoTransactionBehavior.Never;
    return TekSeferdeAsync(db, parti);
}

static Kayit Yeni(Guid parti, int i) => new() { Parti = parti, Kod = Kod(parti, i), Deger = i };

static string Kod(Guid parti, int i) => $"{parti:N}-{i:000}";

static void BenzersizlikHatasi(DbUpdateException ex)
{
    if (ex.InnerException is not SqlException { Number: 2601 })
        throw new InvalidOperationException("SaveChanges benzersiz indeks ihlali dışında bir nedenle düştü.", ex);

    SonHata.Satir = ex.Entries.Count;
}

static string Ozet(List<int> degerler)
    => degerler.Count == 0 ? "" : $"{degerler.Count} satır: {degerler[0]}…{degerler[^1]}";

internal sealed record Beklenen(int Hata, int Komut, int Transaction, int SonHataSatiri, int Added);

internal static class SonHata
{
    public static int Satir;
}
