using System.Reflection;
using FurkanTural_Labs_Application.Diagnostics;
using FurkanTural_Labs_Persistence.Registration;
using Lab_55_QueryClockSql;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

var assembly = Assembly.GetExecutingAssembly();
await using var provider = await LabsHost.StartAsync(assembly);

var connectionString = LabsHost.BuildConfiguration(assembly)
    .GetConnectionString(PersistenceServiceRegistration.ConnectionName)!;

var secenek = new DbContextOptionsBuilder<OlayContext>()
    .UseSqlServer(connectionString)
    .AddInterceptors(new SaatSayaci())
    .Options;

var ileri = DateTime.UtcNow.AddHours(1);
var saat = new SahteSaat(ileri);
var zaman = new SabitZaman(new DateTimeOffset(ileri));

await KosAsync(OlayContext.OlusturSql);

try
{
    var report = new LabReport(
        title: "Lab_55 — Sorgudaki saat: EF Core 10 SQL'e kaç sunucu saati çağrısı yazdı",
        claim: "Her senaryo şimdiki zamanı sorguya farklı bir yoldan veriyor. Ölçülen şey, EF Core'un gönderdiği SQL'deki " +
               "GETUTCDATE(), GETDATE(), SYSUTCDATETIME(), SYSDATETIMEOFFSET() ve SYSDATETIME() çağrılarının sayısı; komutlar bir " +
               "interceptor ile yakalanıyor. Sayı 0 ise saat sorguya istemciden parametre olarak gitti. Her senaryo hangi fonksiyonun " +
               "yazıldığını da denetliyor.",
        metric: "Sunucu saati");

    await report.MeasureAsync(
        "1) Uygulama saati değişkene alındı",
        Expectation.Exactly(0),
        () =>
        {
            var simdi = saat.UtcNow;
            return SayAsync(db => db.Olaylar.Where(x => x.Bitis <= simdi).CountAsync());
        },
        note: "Değer parametre olarak gitti.");

    await report.MeasureAsync(
        "2) Sorgunun içinde saat.UtcNow",
        Expectation.Exactly(0),
        () => SayAsync(db => db.Olaylar.Where(x => x.Bitis <= saat.UtcNow).CountAsync()),
        note: "İfade istemcide hesaplanıp parametreye çevrildi.");

    await report.MeasureAsync(
        "3) Sorgunun içinde TimeProvider.GetUtcNow()",
        Expectation.Exactly(0),
        () => SayAsync(db => db.Olaylar.Where(x => x.Bitis <= zaman.GetUtcNow().UtcDateTime).CountAsync()),
        note: "İstemcide hesaplanıp parametre oldu.");

    await report.MeasureAsync(
        "4) DateTime.UtcNow",
        Expectation.Exactly(1),
        () => SayAsync(db => db.Olaylar.Where(x => x.Bitis <= DateTime.UtcNow).CountAsync(), "GETUTCDATE"),
        note: "GETUTCDATE().");

    await report.MeasureAsync(
        "5) DateTime.Now",
        Expectation.Exactly(1),
        () => SayAsync(db => db.Olaylar.Where(x => x.Bitis <= DateTime.Now).CountAsync(), "GETDATE"),
        note: "GETDATE(): sunucunun yerel saati.");

    await report.MeasureAsync(
        "6) DateTime.Today",
        Expectation.Exactly(1),
        () => SayAsync(db => db.Olaylar.Where(x => x.Gun == DateTime.Today).CountAsync(), "GETDATE"),
        note: "CONVERT(date, GETDATE()): sunucunun yerel tarihi.");

    await report.MeasureAsync(
        "7) DateTimeOffset.UtcNow",
        Expectation.Exactly(1),
        () => SayAsync(db => db.Olaylar.Where(x => x.BitisOfs <= DateTimeOffset.UtcNow).CountAsync(), "SYSUTCDATETIME"),
        note: "SYSUTCDATETIME().");

    await report.MeasureAsync(
        "8) DateTimeOffset.Now",
        Expectation.Exactly(1),
        () => SayAsync(db => db.Olaylar.Where(x => x.BitisOfs <= DateTimeOffset.Now).CountAsync(), "SYSDATETIMEOFFSET"),
        note: "SYSDATETIMEOFFSET().");

    await report.MeasureAsync(
        "9) DateTime.UtcNow.AddMinutes(-30)",
        Expectation.Exactly(1),
        () => SayAsync(db => db.Olaylar.Where(x => x.Bitis <= DateTime.UtcNow.AddMinutes(-30)).CountAsync(), "GETUTCDATE"),
        note: "Aritmetik de sunucuda: DATEADD(minute, ..., GETUTCDATE()).");

    await report.MeasureAsync(
        "10) Aynı sorguda iki kez DateTime.UtcNow",
        Expectation.Exactly(2),
        () => SayAsync(db => db.Olaylar.Where(x => x.Baslangic <= DateTime.UtcNow && x.Bitis > DateTime.UtcNow).CountAsync(),
            "GETUTCDATE", "GETUTCDATE"),
        note: "Her kullanım ayrı bir çağrı.");

    await report.MeasureAsync(
        "11) Projeksiyonda DateTime.UtcNow",
        Expectation.Exactly(1),
        () => SayAsync(db => db.Olaylar.Select(x => new { x.Id, Simdi = DateTime.UtcNow }).ToListAsync(), "GETUTCDATE"),
        note: "SELECT listesine de GETUTCDATE() yazıldı.");

    await report.MeasureAsync(
        "12) ExecuteUpdateAsync, SetProperty(x => x.Guncelleme, DateTime.UtcNow)",
        Expectation.Exactly(0),
        () => SayAsync(async db =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync();
            await db.Olaylar.ExecuteUpdateAsync(s => s.SetProperty(x => x.Guncelleme, DateTime.UtcNow));
            await transaction.RollbackAsync();
        }),
        note: "EF Core 10'da setter bir Action; değer biçimindeki argüman C#'ta hesaplanıp parametre oldu.");

    await report.MeasureAsync(
        "13) ExecuteUpdateAsync, SetProperty(x => x.Guncelleme, x => DateTime.UtcNow)",
        Expectation.Exactly(1),
        () => SayAsync(async db =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync();
            await db.Olaylar.ExecuteUpdateAsync(s => s.SetProperty(x => x.Guncelleme, x => DateTime.UtcNow));
            await transaction.RollbackAsync();
        }, "GETUTCDATE"),
        note: "Değer bir ifade olarak verildi; SET'e GETUTCDATE() yazıldı.");

    await report.MeasureAsync(
        "14) Küresel sorgu süzgecinde DateTime.UtcNow",
        Expectation.Exactly(1),
        () => SayAsync(db => db.SistemSaatliOlaylar.CountAsync(), "GETUTCDATE"),
        note: "Süzgeç her sorguya GETUTCDATE() ekledi.");

    await report.MeasureAsync(
        "15) Küresel sorgu süzgecinde context'in uygulama saati",
        Expectation.Exactly(0),
        () => SayAsync(db => db.UygulamaSaatliOlaylar.CountAsync()),
        note: "Süzgeç saati parametre olarak aldı.");

    return report.Print();
}
finally
{
    await KosAsync(OlayContext.KaldirSql);
}

async Task<int> SayAsync(Func<OlayContext, Task> sorgu, params string[] beklenenFonksiyonlar)
{
    await using var db = new OlayContext(secenek, saat);
    SaatSayaci.Sifirla();

    await sorgu(db);

    if (SaatSayaci.Komutlar.Count == 0)
        throw new InvalidOperationException("Hiç komut yakalanmadı.");

    var fonksiyonlar = SaatSayaci.Fonksiyonlar();
    if (!fonksiyonlar.SequenceEqual(beklenenFonksiyonlar))
        throw new InvalidOperationException(
            $"Beklenen fonksiyonlar [{string.Join(", ", beklenenFonksiyonlar)}], yazılan [{string.Join(", ", fonksiyonlar)}].");

    return SaatSayaci.Cagri();
}

async Task KosAsync(string komut)
{
    await using var db = new OlayContext(secenek, saat);
    await db.Database.ExecuteSqlRawAsync(komut);
}
