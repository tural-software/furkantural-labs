using System.Reflection;
using FurkanTural_Labs_Application.Diagnostics;
using FurkanTural_Labs_Persistence.Registration;
using Lab_47_RetryOnFailure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

var assembly = Assembly.GetExecutingAssembly();
await using var provider = await LabsHost.StartAsync(assembly);

var connectionString = LabsHost.BuildConfiguration(assembly)
    .GetConnectionString(PersistenceServiceRegistration.ConnectionName)!;

var plan = new ArizaPlani();
var yalin = Kurulum(yenidenDene: false);
var dayanikli = Kurulum(yenidenDene: true);
var sayim = new DbContextOptionsBuilder<SiparisContext>().UseSqlServer(connectionString).Options;

await KosAsync(SiparisContext.OlusturSql);

try
{
    var report = new LabReport(
        title: "Lab_47 — Yeniden deneme: tek sipariş isteği kaç sipariş yazıyor",
        claim: "Her senaryo tek bir sipariş isteği gönderiyor ve bağlantıyı bir kez koparıyor: ya INSERT sunucuya " +
               "ulaşmadan ya da sunucu INSERT'i çalıştırdıktan sonra, yanıt istemciye dönerken. Yeniden deneme " +
               "EnableRetryOnFailure ile açılıyor. Ölçülen şey, isteğin anahtarıyla tabloya yazılmış sipariş satırı.",
        metric: "Sipariş");

    await report.MeasureAsync(
        "1) Yeniden deneme yok — INSERT sunucuya ulaşmadan koptu",
        Expectation.Exactly(0),
        () => SiparisVerAsync(yalin, Ariza.IstekUlasmadan, TekKayitAsync, Sonuc.GeciciHata, ekleme: 1, transaction: 0),
        note: "İstisna çağırana ulaştı; sipariş yok. Kullanıcı hata gördü ve gördüğü doğru.");

    await report.MeasureAsync(
        "2) Yeniden deneme yok — sunucu yazdı, yanıt kayboldu",
        Expectation.Exactly(1),
        () => SiparisVerAsync(yalin, Ariza.YanitKayboldu, TekKayitAsync, Sonuc.GeciciHata, ekleme: 1, transaction: 0),
        note: "İstisna çağırana ulaştı ama sipariş yazılmıştı. Kullanıcı hata gördü; yeniden tıklarsa ikinci sipariş " +
              "oluşur.");

    await report.MeasureAsync(
        "3) EnableRetryOnFailure — tek SaveChanges, INSERT ulaşmadan koptu",
        Expectation.Exactly(1),
        () => SiparisVerAsync(dayanikli, Ariza.IstekUlasmadan, TekKayitAsync, Sonuc.Basari, ekleme: 2, transaction: 0),
        note: "Strateji SaveChanges'i yeniden çalıştırdı; ikinci INSERT yazdı. Çağıran istisna görmedi.");

    await report.MeasureAsync(
        "4) EnableRetryOnFailure — tek SaveChanges, sunucu yazdı, yanıt kayboldu",
        Expectation.Exactly(2),
        () => SiparisVerAsync(dayanikli, Ariza.YanitKayboldu, TekKayitAsync, Sonuc.Basari, ekleme: 2, transaction: 0),
        note: "Tek komutluk kayıtta EF Core transaction açmıyor; ilk INSERT kendi başına kalıcı oldu. Strateji bunu " +
              "bilemedi ve INSERT'i yeniden gönderdi. Çağıran istisna görmedi.");

    await report.MeasureAsync(
        "5) EnableRetryOnFailure — sipariş + 3 kalem tek SaveChanges, yanıt kayboldu",
        Expectation.Exactly(1),
        () => SiparisVerAsync(dayanikli, Ariza.YanitKayboldu, KalemliKayitAsync, Sonuc.Basari, ekleme: 2, transaction: 2),
        note: "Birden çok komut olduğu için EF Core her denemede kendi transaction'ını açtı; ilk denemenin INSERT'i " +
              "geri alındı.");

    await report.MeasureAsync(
        "6) EnableRetryOnFailure + BeginTransactionAsync — arıza yok",
        Expectation.Exactly(0),
        () => SiparisVerAsync(dayanikli, Ariza.Yok, ElleTransactionAsync, Sonuc.KullaniciTransactioni, ekleme: 0, transaction: 1),
        note: "Arıza enjekte edilmedi; SaveChanges yine de InvalidOperationException fırlattı ve INSERT hiç " +
              "gönderilmedi. Strateji elle açılmış transaction'ı yeniden deneyemeyeceği için reddediyor.");

    await report.MeasureAsync(
        "7) CreateExecutionStrategy().ExecuteAsync içinde transaction — yanıt kayboldu",
        Expectation.Exactly(1),
        () => SiparisVerAsync(dayanikli, Ariza.YanitKayboldu, StratejiIcindeTransactionAsync, Sonuc.Basari, ekleme: 2, transaction: 2),
        note: "Transaction stratejinin içinde açıldı; ilk deneme geri alındı, bütün blok yeniden çalıştı.");

    await report.MeasureAsync(
        "8) EnableRetryOnFailure + BeginTransactionAsync — önce sorgu, arıza yok",
        Expectation.Exactly(0),
        () => SiparisVerAsync(dayanikli, Ariza.Yok, SorguluElleTransactionAsync, Sonuc.KullaniciTransactioni, ekleme: 0, transaction: 1),
        note: "Transaction'dan sonraki ilk iş, siparişin daha önce yazılıp yazılmadığını soran bir sorgu. Ret o sorguda " +
              "geldi; sorgu da INSERT de veritabanına gönderilmedi.");

    return report.Print();
}
finally
{
    await KosAsync(SiparisContext.KaldirSql);
}

DbContextOptions<SiparisContext> Kurulum(bool yenidenDene)
    => new DbContextOptionsBuilder<SiparisContext>()
        .UseSqlServer(connectionString, sql =>
        {
            if (yenidenDene)
                sql.EnableRetryOnFailure(maxRetryCount: 3, maxRetryDelay: TimeSpan.FromMilliseconds(50), errorNumbersToAdd: null);
        })
        .AddInterceptors(new KomutArizasi(plan), new TransactionSayaci(plan))
        .Options;

async Task<int> SiparisVerAsync(
    DbContextOptions<SiparisContext> kurulum, Ariza ariza, Func<SiparisContext, Guid, Task> islem,
    Sonuc beklenen, int ekleme, int transaction)
{
    var anahtar = Guid.NewGuid();
    plan.Kur(ariza);

    Exception? hata = null;
    await using (var db = new SiparisContext(kurulum))
    {
        try
        {
            await islem(db, anahtar);
        }
        catch (Exception ex)
        {
            hata = ex;
        }
    }

    var gercek = Sinifla(hata);
    if (gercek != beklenen)
        throw new InvalidOperationException(
            $"Sonuç {beklenen} olmalıydı, {gercek} oldu: {hata?.GetType().Name}: {hata?.Message}");
    if (ariza != Ariza.Yok && !plan.Tetiklendi)
        throw new InvalidOperationException("Arıza tetiklenmedi.");
    if (plan.SiparisEkleme != ekleme)
        throw new InvalidOperationException($"{ekleme} sipariş INSERT'i bekleniyordu, {plan.SiparisEkleme} görüldü.");
    if (plan.BaslayanTransaction != transaction)
        throw new InvalidOperationException($"{transaction} transaction bekleniyordu, {plan.BaslayanTransaction} başladı.");
    if (plan.SiparisSorgusu != 0)
        throw new InvalidOperationException($"Sipariş sorgusu veritabanına gitmemeliydi, {plan.SiparisSorgusu} kez gitti.");

    await using var sayac = new SiparisContext(sayim);
    return await sayac.Siparisler.CountAsync(s => s.IstekAnahtari == anahtar);
}

static Sonuc Sinifla(Exception? hata)
{
    if (hata is null)
        return Sonuc.Basari;
    if (hata is InvalidOperationException && hata.Message.Contains("user-initiated transactions", StringComparison.Ordinal))
        return Sonuc.KullaniciTransactioni;

    for (var e = hata; e is not null; e = e.InnerException)
        if (e is TimeoutException)
            return Sonuc.GeciciHata;

    return Sonuc.Beklenmeyen;
}

static Siparis YeniSiparis(Guid anahtar) => new() { IstekAnahtari = anahtar, Tutar = 250m };

static async Task TekKayitAsync(SiparisContext db, Guid anahtar)
{
    db.Siparisler.Add(YeniSiparis(anahtar));
    await db.SaveChangesAsync();
}

static async Task KalemliKayitAsync(SiparisContext db, Guid anahtar)
{
    var siparis = YeniSiparis(anahtar);
    siparis.Kalemler.AddRange(
    [
        new Kalem { Urun = "Klavye", Adet = 1 },
        new Kalem { Urun = "Fare", Adet = 1 },
        new Kalem { Urun = "Kablo", Adet = 2 }
    ]);
    db.Siparisler.Add(siparis);
    await db.SaveChangesAsync();
}

static async Task ElleTransactionAsync(SiparisContext db, Guid anahtar)
{
    await using var transaction = await db.Database.BeginTransactionAsync();
    db.Siparisler.Add(YeniSiparis(anahtar));
    await db.SaveChangesAsync();
    await transaction.CommitAsync();
}

static async Task SorguluElleTransactionAsync(SiparisContext db, Guid anahtar)
{
    await using var transaction = await db.Database.BeginTransactionAsync();
    if (await db.Siparisler.AnyAsync(s => s.IstekAnahtari == anahtar))
        return;

    db.Siparisler.Add(YeniSiparis(anahtar));
    await db.SaveChangesAsync();
    await transaction.CommitAsync();
}

static async Task StratejiIcindeTransactionAsync(SiparisContext db, Guid anahtar)
{
    db.Siparisler.Add(YeniSiparis(anahtar));
    var strateji = db.Database.CreateExecutionStrategy();
    await strateji.ExecuteAsync(async () =>
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    });
}

async Task KosAsync(string komut)
{
    await using var db = new SiparisContext(sayim);
    await db.Database.ExecuteSqlRawAsync(komut);
}

enum Sonuc
{
    Basari,
    GeciciHata,
    KullaniciTransactioni,
    Beklenmeyen
}
