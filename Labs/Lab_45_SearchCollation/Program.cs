using System.Globalization;
using System.Reflection;
using FurkanTural_Labs_Application.Diagnostics;
using FurkanTural_Labs_Persistence.Registration;
using Lab_45_SearchCollation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

var assembly = Assembly.GetExecutingAssembly();
await using var provider = await LabsHost.StartAsync(assembly);

var connectionString = LabsHost.BuildConfiguration(assembly)
    .GetConnectionString(PersistenceServiceRegistration.ConnectionName)!;
var kurulum = new DbContextOptionsBuilder<YaziContext>().UseSqlServer(connectionString).Options;

var grup = Basliklar.Olustur();
var turkce = CultureInfo.GetCultureInfo("tr-TR").CompareInfo;
int[] hic = [];
var butunIstek = grup.BuyukIstek.Concat(grup.KucukIstek).ToArray();

await using (var db = new YaziContext(kurulum))
{
    await db.Database.ExecuteSqlRawAsync(YaziContext.OlusturSql);
    db.Yazilar.AddRange(grup.Yazilar);
    await db.SaveChangesAsync();
}

try
{
    var report = new LabReport(
        title: "Lab_45 — Arama ve harmanlama: aynı Contains kaç satır buluyor",
        claim: $"Tabloda {Basliklar.Toplam} başlık var ve Baslik sütununun harmanlaması {YaziContext.SutunHarmanlamasi}. " +
               $"{Basliklar.NetIceren} başlıkta '.NET', {Basliklar.BuyukIstekIceren} başlığın başında 'İstek', " +
               $"{Basliklar.KucukIstekIceren} başlığın ortasında küçük harfle 'istek' geçiyor. Senaryolar aynı " +
               "Contains aramasını veritabanında farklı harmanlamalarla ve bellekte farklı karşılaştırmalarla " +
               "çalıştırıyor. Ölçülen şey bulunan satır sayısı.",
        metric: "Satır");

    await report.MeasureAsync(
        $"1) \"net\" — veritabanı, {YaziContext.SutunHarmanlamasi}",
        Expectation.Exactly(Basliklar.NetIceren),
        () => SayAsync(db => Ara(db, "net"), grup.Net),
        note: "CI, büyük-küçük harfi yok sayar: '.NET' içeren 12 başlık geldi.");

    await report.MeasureAsync(
        "2) \"net\" — bellek, Contains",
        Expectation.Exactly(0),
        () => BellekteSay(b => b.Contains("net"), hic),
        note: "Aynı ifade derlenip listeye uygulandı: string.Contains sıralı (ordinal) karşılaştırır, 'NET' 'net' değil.");

    await report.MeasureAsync(
        "3) \"net\" — bellek, OrdinalIgnoreCase",
        Expectation.Exactly(Basliklar.NetIceren),
        () => BellekteSay(b => b.Contains("net", StringComparison.OrdinalIgnoreCase), grup.Net));

    await report.MeasureAsync(
        $"4) \"istek\" — veritabanı, {YaziContext.SutunHarmanlamasi}",
        Expectation.Exactly(Basliklar.KucukIstekIceren),
        () => SayAsync(db => Ara(db, "istek"), grup.KucukIstek),
        note: "Bu Latin harmanlamasında 'İ', 'I' harfinin noktalı biçimi; 'İ' ile 'i' arasında hem büyük-küçük harf " +
              "hem işaret farkı var. CI ilkini yok sayıyor, AS ikincisini sayıyor; 'İstek' ile başlayan 6 başlık gelmedi.");

    await report.MeasureAsync(
        "5) \"istek\" — bellek, OrdinalIgnoreCase",
        Expectation.Exactly(Basliklar.KucukIstekIceren),
        () => BellekteSay(b => b.Contains("istek", StringComparison.OrdinalIgnoreCase), grup.KucukIstek),
        note: "Sıralı karşılaştırmada 'i' harfinin büyüğü 'I'; 'İ' ayrı bir karakter.");

    await report.MeasureAsync(
        $"6) \"istek\" — veritabanı, Collate({YaziContext.Turkce})",
        Expectation.Exactly(Basliklar.BuyukIstekIceren + Basliklar.KucukIstekIceren),
        () => SayAsync(db => Ara(db, "istek", YaziContext.Turkce), butunIstek),
        note: "Türkçe harmanlamada 'i' harfinin büyüğü 'İ': on başlığın onu geldi.");

    await report.MeasureAsync(
        "7) \"istek\" — bellek, tr-TR, IgnoreCase",
        Expectation.Exactly(Basliklar.BuyukIstekIceren + Basliklar.KucukIstekIceren),
        () => BellekteSay(b => turkce.IndexOf(b, "istek", CompareOptions.IgnoreCase) >= 0, butunIstek));

    await report.MeasureAsync(
        $"8) \"istek\" — veritabanı, Collate({YaziContext.AksanDuyarsiz})",
        Expectation.Exactly(Basliklar.BuyukIstekIceren + Basliklar.KucukIstekIceren),
        () => SayAsync(db => Ara(db, "istek", YaziContext.AksanDuyarsiz), butunIstek),
        note: "AI işaret farkını da yok sayar; 'İ' noktası silinince 'I', o da 'i' ile eşleşir.");

    await report.MeasureAsync(
        $"9) \"ISTEK\" — veritabanı, {YaziContext.SutunHarmanlamasi}",
        Expectation.Exactly(Basliklar.KucukIstekIceren),
        () => SayAsync(db => Ara(db, "ISTEK"), grup.KucukIstek),
        note: "Türkçe klavyesi olmayan kullanıcının yazdığı 'ISTEK' Latin harmanlamasında 'istek' ile eşleşir.");

    await report.MeasureAsync(
        $"10) \"ISTEK\" — veritabanı, Collate({YaziContext.Turkce})",
        Expectation.Exactly(0),
        () => SayAsync(db => Ara(db, "ISTEK", YaziContext.Turkce), hic),
        note: "Türkçe harmanlamada 'I' harfinin küçüğü 'ı'; 'ıstek' geçen başlık yok.");

    await report.MeasureAsync(
        $"11) \"ISTEK\" — veritabanı, Collate({YaziContext.AksanDuyarsiz})",
        Expectation.Exactly(Basliklar.BuyukIstekIceren + Basliklar.KucukIstekIceren),
        () => SayAsync(db => Ara(db, "ISTEK", YaziContext.AksanDuyarsiz), butunIstek));

    return report.Print();
}
finally
{
    await using var db = new YaziContext(kurulum);
    await db.Database.ExecuteSqlRawAsync(YaziContext.KaldirSql);
}

async Task<int> SayAsync(Func<YaziContext, Task<List<int>>> ara, int[] beklenenIdler)
{
    await using var db = new YaziContext(kurulum);
    return Denetle(await ara(db), beklenenIdler);
}

Task<int> BellekteSay(Func<string, bool> uyar, int[] beklenenIdler)
    => Task.FromResult(Denetle(grup.Yazilar.Where(y => uyar(y.Baslik)).Select(y => y.Id).ToList(), beklenenIdler));

static int Denetle(List<int> bulunan, int[] beklenenIdler)
{
    if (!bulunan.Order().SequenceEqual(beklenenIdler.Order()))
        throw new InvalidOperationException(
            $"Arama {bulunan.Count} satır döndürdü; beklenen {beklenenIdler.Length} başlıkla birebir aynı değil.");

    return bulunan.Count;
}

static Task<List<int>> Ara(YaziContext db, string aranan, string? harmanlama = null)
    => harmanlama switch
    {
        null => db.Yazilar.Where(y => y.Baslik.Contains(aranan)).Select(y => y.Id).ToListAsync(),
        YaziContext.Turkce => db.Yazilar
            .Where(y => EF.Functions.Collate(y.Baslik, YaziContext.Turkce).Contains(aranan))
            .Select(y => y.Id)
            .ToListAsync(),
        YaziContext.AksanDuyarsiz => db.Yazilar
            .Where(y => EF.Functions.Collate(y.Baslik, YaziContext.AksanDuyarsiz).Contains(aranan))
            .Select(y => y.Id)
            .ToListAsync(),
        _ => throw new ArgumentOutOfRangeException(nameof(harmanlama)),
    };
