using System.Reflection;
using FurkanTural_Labs_Application.Diagnostics;
using FurkanTural_Labs_Persistence.Registration;
using Lab_48_DefaultValueSentinel;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Configuration;

const int YaziSayisi = 100;

var assembly = Assembly.GetExecutingAssembly();
await using var provider = await LabsHost.StartAsync(assembly);

var connectionString = LabsHost.BuildConfiguration(assembly)
    .GetConnectionString(PersistenceServiceRegistration.ConnectionName)!;

var kayit = new KomutKaydi();
var secenekler = new DbContextOptionsBuilder<YaziContext>()
    .UseSqlServer(connectionString)
    .ReplaceService<IModelCacheKeyFactory, YapilandirmaAnahtari>()
    .AddInterceptors(kayit)
    .Options;

await KosAsync(YaziContext.OlusturSql);

try
{
    var report = new LabReport(
        title: "Lab_48 — Veritabanı varsayılanı: 100 yazıdan kaçı nesnedeki değerle yazılmadı",
        claim: "Tabloda dört DEFAULT kısıtı var: Durum = Yayinda, YorumSiniri = 50, OkunmaSayisi = 0, YorumaAcik = 1. " +
               "Her senaryo aynı tabloya 100 yazıyı tek SaveChanges'te ekliyor; 1–8'de her yazıya Durum = Taslak, " +
               "YorumSiniri = 0, OkunmaSayisi = 0, YorumaAcik = false atanıyor, 9'da Durum atanmıyor. Değişen yalnızca " +
               "EF Core modelindeki yapılandırma. Ölçülen şey, en az bir değeri kayıttan önce nesnede görünen değerden " +
               "farklı saklanan satır.",
        metric: "Yanlış");

    await report.MeasureAsync(
        "1) Modelde varsayılan yok — DEFAULT yalnızca tabloda",
        Expectation.Exactly(0),
        () => EkleAsync(Yapilandirma.VarsayilanYok, ozellik: null, sentinel: null, atlanan: null),
        note: "EF Core dört sütunu da her satırda gönderdi; tablodaki DEFAULT'lar hiç devreye girmedi.");

    await report.MeasureAsync(
        "2) Durum: HasDefaultValue(Yayinda)",
        Expectation.Exactly(YaziSayisi),
        () => EkleAsync(Yapilandirma.DurumVarsayilani, nameof(Yazi.Durum), YaziDurumu.Taslak, atlanan: nameof(Yazi.Durum)),
        note: "Sentinel, enum'un CLR varsayılanı Taslak. Taslak atanan satırlarda Durum INSERT'e hiç girmedi, tablo " +
              "Yayinda yazdı ve EF Core bu değeri nesnelere geri okudu.");

    await report.MeasureAsync(
        "3) YorumSiniri: HasDefaultValue(50)",
        Expectation.Exactly(YaziSayisi),
        () => EkleAsync(Yapilandirma.YorumSiniriVarsayilani, nameof(Yazi.YorumSiniri), 0, atlanan: nameof(Yazi.YorumSiniri)),
        note: "Sentinel 0. Yorum sınırı 0 olarak atanan yazıların hepsi 50 sınırla kaydedildi.");

    await report.MeasureAsync(
        "4) OkunmaSayisi: HasDefaultValue(0)",
        Expectation.Exactly(0),
        () => EkleAsync(Yapilandirma.OkunmaSayisiVarsayilani, nameof(Yazi.OkunmaSayisi), 0, atlanan: nameof(Yazi.OkunmaSayisi)),
        note: "Sentinel 0 ve sütun her satırda atlandı; tablonun varsayılanı da 0 olduğu için atanan değer yazıldı.");

    await report.MeasureAsync(
        "5) YorumaAcik: HasDefaultValue(true)",
        Expectation.Exactly(0),
        () => EkleAsync(Yapilandirma.YorumaAcikVarsayilani, nameof(Yazi.YorumaAcik), true, atlanan: null),
        note: "bool için EF Core sentinel'i varsayılan değere, true'ya çekti. false sentinel olmadığı için her satırda " +
              "gönderildi.");

    await report.MeasureAsync(
        "6) YorumaAcik: HasDefaultValueSql(\"CONVERT(bit, 1)\")",
        Expectation.Exactly(YaziSayisi),
        () => EkleAsync(Yapilandirma.YorumaAcikSqlVarsayilani, nameof(Yazi.YorumaAcik), false, atlanan: nameof(Yazi.YorumaAcik)),
        note: "Varsayılan SQL ifadesi olunca EF Core değeri bilemiyor; sentinel CLR varsayılanı false'ta kaldı. " +
              "Yorumları kapatılan yazıların hepsi yoruma açık kaydedildi.");

    await report.MeasureAsync(
        "7) Durum: HasDefaultValue(Yayinda) + HasSentinel(Yayinda)",
        Expectation.Exactly(0),
        () => EkleAsync(Yapilandirma.DurumSentinel, nameof(Yazi.Durum), YaziDurumu.Yayinda, atlanan: null),
        note: "Sentinel elle Yayinda yapıldı; Taslak artık 'atanmamış' sayılmıyor ve gönderiliyor. EF Core'un bool " +
              "için kendiliğinden yaptığı budur.");

    await report.MeasureAsync(
        "8) Durum: HasDefaultValue(Yayinda), nullable backing field",
        Expectation.Exactly(0),
        () => EkleAsync(Yapilandirma.DurumNullableAlan, nameof(AlanliYazi.Durum), sentinel: null, atlanan: null),
        note: "Özellik YaziDurumu, alanı YaziDurumu?. Taslak atanınca alan dolu ve değer gönderiliyor.");

    await report.MeasureAsync(
        "9) Durum: HasDefaultValue(Yayinda), nullable backing field, Durum atanmadı",
        Expectation.Exactly(0),
        () => EkleAsync(Yapilandirma.DurumNullableAlan, nameof(AlanliYazi.Durum), sentinel: null, atlanan: nameof(AlanliYazi.Durum), durumAta: false),
        note: "Atanmamış alan null kaldı ve sentinel'e eşitti; Durum INSERT'e girmedi, tablo Yayinda yazdı. Nesne " +
              "kayıttan önce de Yayinda gösteriyordu.");

    return report.Print();
}
finally
{
    await KosAsync(YaziContext.KaldirSql);
}

async Task<int> EkleAsync(Yapilandirma yapilandirma, string? ozellik, object? sentinel, string? atlanan, bool durumAta = true)
{
    var parti = Guid.NewGuid();
    var alanli = yapilandirma == Yapilandirma.DurumNullableAlan;

    await using var db = new YaziContext(secenekler, yapilandirma);
    MetaVeriyiDogrula(db.Model, alanli ? typeof(AlanliYazi) : typeof(Yazi), ozellik, sentinel);

    List<Func<(YaziDurumu Durum, int YorumSiniri, int OkunmaSayisi, bool YorumaAcik)>> bellekte = [];
    for (var i = 0; i < YaziSayisi; i++)
    {
        if (alanli)
        {
            var yazi = new AlanliYazi { Parti = parti, Baslik = $"Taslak {i}", YorumSiniri = 0, OkunmaSayisi = 0, YorumaAcik = false };
            if (durumAta)
                yazi.Durum = YaziDurumu.Taslak;
            db.Add(yazi);
            bellekte.Add(() => (yazi.Durum, yazi.YorumSiniri, yazi.OkunmaSayisi, yazi.YorumaAcik));
        }
        else
        {
            var yazi = new Yazi { Parti = parti, Baslik = $"Taslak {i}", Durum = YaziDurumu.Taslak, YorumSiniri = 0, OkunmaSayisi = 0, YorumaAcik = false };
            db.Add(yazi);
            bellekte.Add(() => (yazi.Durum, yazi.YorumSiniri, yazi.OkunmaSayisi, yazi.YorumaAcik));
        }
    }

    var oncesi = bellekte.Select(b => b()).Distinct().ToList();
    if (oncesi.Count != 1)
        throw new InvalidOperationException("Kayıttan önce bütün yazılar aynı değerleri taşımalıydı.");
    var nesnede = oncesi[0];
    var beklenenOncesi = (durumAta ? YaziDurumu.Taslak : YaziDurumu.Yayinda, 0, 0, false);
    if (nesnede != beklenenOncesi)
        throw new InvalidOperationException($"Kayıttan önce nesne {beklenenOncesi} göstermeliydi, {nesnede} gösterdi.");

    kayit.Temizle();
    await db.SaveChangesAsync();

    SutunlariDogrula(atlanan);

    var bellekteYanlis = bellekte.Select(b => b()).Count(d => d != nesnede);

    await using var sayac = new YaziContext(secenekler, Yapilandirma.VarsayilanYok);
    var satirlar = await sayac.Set<Yazi>()
        .Where(y => y.Parti == parti)
        .Select(y => new { y.Durum, y.YorumSiniri, y.OkunmaSayisi, y.YorumaAcik })
        .ToListAsync();

    if (satirlar.Count != YaziSayisi)
        throw new InvalidOperationException($"{YaziSayisi} satır bekleniyordu, {satirlar.Count} yazıldı.");

    var yanlis = satirlar.Count(s => (s.Durum, s.YorumSiniri, s.OkunmaSayisi, s.YorumaAcik) != nesnede);
    if (bellekteYanlis != yanlis)
        throw new InvalidOperationException(
            $"Bellekteki nesneler veritabanıyla aynı olmalıydı: bellekte {bellekteYanlis}, tabloda {yanlis} yanlış.");

    return yanlis;
}

static void MetaVeriyiDogrula(IModel model, Type tur, string? ozellik, object? sentinel)
{
    var varlik = model.FindEntityType(tur)!;
    string[] sutunlar = [nameof(Yazi.Durum), nameof(Yazi.YorumSiniri), nameof(Yazi.OkunmaSayisi), nameof(Yazi.YorumaAcik)];

    foreach (var ad in sutunlar)
    {
        var p = varlik.FindProperty(ad)!;
        var beklenen = ad == ozellik ? ValueGenerated.OnAdd : ValueGenerated.Never;
        if (p.ValueGenerated != beklenen)
            throw new InvalidOperationException($"{ad}: ValueGenerated {beklenen} olmalıydı, {p.ValueGenerated} oldu.");
    }

    if (ozellik is null)
        return;

    var gercek = varlik.FindProperty(ozellik)!.Sentinel;
    if (!Equals(gercek, sentinel))
        throw new InvalidOperationException($"{ozellik}: sentinel {sentinel ?? "null"} olmalıydı, {gercek ?? "null"} oldu.");
}

void SutunlariDogrula(string? atlanan)
{
    var listeler = kayit.EklenenSutunlar();
    if (listeler.Count == 0)
        throw new InvalidOperationException("INSERT komutu görülmedi.");

    string[] sutunlar = [nameof(Yazi.Durum), nameof(Yazi.YorumSiniri), nameof(Yazi.OkunmaSayisi), nameof(Yazi.YorumaAcik)];
    foreach (var liste in listeler)
        foreach (var ad in sutunlar)
        {
            var gonderildi = liste.Contains(ad);
            if (gonderildi == (ad == atlanan))
                throw new InvalidOperationException(
                    $"{ad} sütunu INSERT'te {(gonderildi ? "olmamalıydı" : "olmalıydı")}: ({string.Join(", ", liste)}).");
        }
}

async Task KosAsync(string komut)
{
    await using var db = new YaziContext(secenekler, Yapilandirma.VarsayilanYok);
    await db.Database.ExecuteSqlRawAsync(komut);
}
