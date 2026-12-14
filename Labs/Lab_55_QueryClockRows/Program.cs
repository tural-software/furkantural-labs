using System.Reflection;
using FurkanTural_Labs_Application.Diagnostics;
using FurkanTural_Labs_Persistence.Registration;
using Lab_55_QueryClockRows;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

var assembly = Assembly.GetExecutingAssembly();
await using var provider = await LabsHost.StartAsync(assembly);

var connectionString = LabsHost.BuildConfiguration(assembly)
    .GetConnectionString(PersistenceServiceRegistration.ConnectionName)!;

var secenek = new DbContextOptionsBuilder<KayitContext>().UseSqlServer(connectionString).Options;

var gercek = DateTime.UtcNow;
var kurulus = new DateTime(gercek.Year, gercek.Month, gercek.Day, gercek.Hour, gercek.Minute, gercek.Second, DateTimeKind.Utc);
var ileri = kurulus.AddHours(1);
var saat = new SahteSaat(ileri);
var zaman = new SabitZaman(new DateTimeOffset(ileri));
var toplam = KayitContext.Dolan + KayitContext.Suren;

await KosAsync(KayitContext.OlusturSql);

try
{
    await TohumlaAsync();
    await SunucuSaatiniDenetleAsync();

    var report = new LabReport(
        title: "Lab_55 — Sorgudaki saat: uygulama saati 1 saat ileri alınınca süresi dolan 10 kaydın kaçı bulundu",
        claim: $"Tabloda {toplam} kayıt var: {KayitContext.Dolan}'unun bitişi kuruluştan 30 dakika, {KayitContext.Suren}'unun 2 saat sonra. " +
               "Uygulamanın saati (sahte saat ve TimeProvider) kuruluştan 1 saat ileride; ona göre süresi dolan 10 kayıt. " +
               "Her senaryo şimdiki zamanı sorguya farklı bir yoldan veriyor. Ölçülen şey, sorgunun süresi dolmuş saydığı kayıt sayısı. " +
               "Sorgunun döndürdüğü kayıtların hepsinin gerçekten süresi dolanlardan olduğu da denetleniyor.",
        metric: "Süresi dolmuş");

    await report.MeasureAsync(
        "1) Uygulama saati değişkene alındı",
        Expectation.Exactly(KayitContext.Dolan),
        () =>
        {
            var simdi = saat.UtcNow;
            return SayAsync(db => db.Kayitlar.Where(x => x.BitisZamani <= simdi));
        },
        note: "Değer sorguya parametre olarak gitti; sahte saatin değeri.");

    await report.MeasureAsync(
        "2) DateTime.UtcNow değişkene alındı",
        Expectation.Exactly(0),
        () =>
        {
            var simdi = DateTime.UtcNow;
            return SayAsync(db => db.Kayitlar.Where(x => x.BitisZamani <= simdi));
        },
        note: "Parametre gitti ama değer uygulamanın gerçek saatinden okundu; sahte saat devreye girmedi.");

    await report.MeasureAsync(
        "3) Sorgunun içinde saat.UtcNow",
        Expectation.Exactly(KayitContext.Dolan),
        () => SayAsync(db => db.Kayitlar.Where(x => x.BitisZamani <= saat.UtcNow)),
        note: "EF Core ifadeyi sorgu çalışırken istemcide hesaplayıp parametreye çevirdi.");

    await report.MeasureAsync(
        "4) Sorgunun içinde TimeProvider.GetUtcNow()",
        Expectation.Exactly(KayitContext.Dolan),
        () => SayAsync(db => db.Kayitlar.Where(x => x.BitisZamani <= zaman.GetUtcNow().UtcDateTime)),
        note: "Bu da istemcide hesaplanıp parametre oldu.");

    await report.MeasureAsync(
        "5) Sorgunun içinde DateTime.UtcNow",
        Expectation.Exactly(0),
        () => SayAsync(db => db.Kayitlar.Where(x => x.BitisZamani <= DateTime.UtcNow)),
        note: "EF Core bu üyeyi istemcide hesaplamıyor; SQL'e GETUTCDATE() yazdı ve saat veritabanı sunucusundan okundu.");

    await report.MeasureAsync(
        "6) ExecuteDeleteAsync, uygulama saati değişkende",
        Expectation.Exactly(KayitContext.Dolan),
        () =>
        {
            var simdi = saat.UtcNow;
            return SilAsync(db => db.Kayitlar.Where(x => x.BitisZamani <= simdi));
        },
        note: "Silinen kayıtlar transaction geri alınarak yerine kondu.");

    await report.MeasureAsync(
        "7) ExecuteDeleteAsync, sorgunun içinde DateTime.UtcNow",
        Expectation.Exactly(0),
        () => SilAsync(db => db.Kayitlar.Where(x => x.BitisZamani <= DateTime.UtcNow)),
        note: "DELETE'in WHERE'i GETUTCDATE() ile karşılaştırdı; hiçbir kayıt silinmedi.");

    await report.MeasureAsync(
        "8) Küresel sorgu süzgecinde DateTime.UtcNow",
        Expectation.Exactly(0),
        async () =>
        {
            await using var db = Yeni();
            return toplam - await db.SistemSaatliKayitlar.CountAsync();
        },
        note: "Süzgeç de GETUTCDATE() ile çevrildi; 20 kaydın 20'si göründü.");

    await report.MeasureAsync(
        "9) Küresel sorgu süzgecinde context'in uygulama saati",
        Expectation.Exactly(KayitContext.Dolan),
        async () =>
        {
            await using var db = Yeni();
            return toplam - await db.UygulamaSaatliKayitlar.CountAsync();
        },
        note: "Süzgeç context'in saatini her sorguda parametre olarak okudu; süresi dolan 10 kayıt gizlendi.");

    return report.Print();
}
finally
{
    await KosAsync(KayitContext.KaldirSql);
}

KayitContext Yeni() => new(secenek, saat);

async Task<int> SayAsync(Func<KayitContext, IQueryable<Kayit>> sorgu)
{
    await using var db = Yeni();
    var idler = await sorgu(db).Select(x => x.Id).ToListAsync();

    if (idler.Any(id => id > KayitContext.Dolan))
        throw new InvalidOperationException("Süresi dolmamış bir kayıt dolmuş sayıldı.");

    return idler.Count;
}

async Task<int> SilAsync(Func<KayitContext, IQueryable<Kayit>> sorgu)
{
    int silinen;

    await using (var db = Yeni())
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        silinen = await sorgu(db).ExecuteDeleteAsync();
        await transaction.RollbackAsync();
    }

    await using var okuyucu = Yeni();
    var kalan = await okuyucu.Kayitlar.CountAsync();
    if (kalan != toplam)
        throw new InvalidOperationException($"Geri almadan sonra {toplam} kayıt beklendi, {kalan} var.");

    return silinen;
}

async Task TohumlaAsync()
{
    await using var db = Yeni();

    for (var id = 1; id <= toplam; id++)
    {
        var bitis = id <= KayitContext.Dolan ? kurulus.AddMinutes(30) : kurulus.AddHours(2);
        db.Kayitlar.Add(new Kayit { Id = id, BitisZamani = bitis });
        db.SistemSaatliKayitlar.Add(new SistemSaatliKayit { Id = id, BitisZamani = bitis });
        db.UygulamaSaatliKayitlar.Add(new UygulamaSaatliKayit { Id = id, BitisZamani = bitis });
    }

    await db.SaveChangesAsync();
}

async Task SunucuSaatiniDenetleAsync()
{
    await using var db = Yeni();
    var fark = await db.Database
        .SqlQuery<int>($"SELECT DATEDIFF(second, {DateTime.UtcNow}, GETUTCDATE()) AS Value")
        .SingleAsync();

    if (Math.Abs(fark) > 600)
        throw new InvalidOperationException($"Veritabanı sunucusunun saati uygulamanınkinden {fark} saniye farklı; laboratuvar 10 dakikadan küçük fark varsayıyor.");
}

async Task KosAsync(string komut)
{
    await using var db = Yeni();
    await db.Database.ExecuteSqlRawAsync(komut);
}
