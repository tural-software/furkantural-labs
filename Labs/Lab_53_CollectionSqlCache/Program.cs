using System.Reflection;
using FurkanTural_Labs_Application.Diagnostics;
using FurkanTural_Labs_Persistence.Registration;
using Lab_53_CollectionSqlCache;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.Extensions.Configuration;

const int Tekrar = 100;

var assembly = Assembly.GetExecutingAssembly();
await using var provider = await LabsHost.StartAsync(assembly);

var connectionString = LabsHost.BuildConfiguration(assembly)
    .GetConnectionString(PersistenceServiceRegistration.ConnectionName)!;

var varsayilan = Secenekler(mod: null);
var tekParametre = Secenekler(ParameterTranslationMode.Parameter);
var sabit = Secenekler(ParameterTranslationMode.Constant);

await KosAsync(YaziContext.OlusturSql);

try
{
    var report = new LabReport(
        title: "Lab_53 — Contains ile Id listesi: aynı sorgunun 100 çalıştırmasında EF Core SQL'i kaç kez üretti",
        claim: "Her senaryo aynı LINQ sorgusunu 100 kez çalıştırıyor. Değişen sorgunun biçimi ve EF Core'un listeyi SQL'e çevirme modu. " +
               "Ölçülen şey, EF Core'un SQL üreticisini kaç kez kurduğu; üretici yalnızca komut önbelleğinde karşılık bulunamadığında " +
               "kuruluyor. Fabrika, sayan bir alt sınıfla değiştirildi.",
        metric: "SQL üretimi");

    await report.MeasureAsync(
        "1) Skaler parametre, 100 farklı Id",
        Expectation.Exactly(1),
        () => CalistirAsync(varsayilan, Enumerable.Range(1, Tekrar).Select(id =>
            (Func<YaziContext, Task<int>>)(db => db.Yazilar.TagWith("C1").Where(y => y.Id == id).Select(y => y.Id).CountAsync())), 1),
        note: "Önbellek anahtarı değerleri değil, parametrelerin null olup olmadığını taşıyor: ilk çalıştırma üretti, 99'u önbellekten.");

    await report.MeasureAsync(
        "2) EF Core 10 varsayılanı, 7 elemanlı 100 farklı liste",
        Expectation.Exactly(Tekrar),
        () => CalistirAsync(varsayilan, YediliListeler(Tekrar).Select(ids =>
            (Func<YaziContext, Task<int>>)(db => db.Yazilar.TagWith("C2").Where(y => ids.Contains(y.Id)).Select(y => y.Id).CountAsync())), 7),
        note: "Liste parametrelere açılırken EF Core komut önbelleğini bu sorgu için kapatıyor; her çalıştırma SQL'i baştan üretti.");

    var ayni = Enumerable.Range(1, 7).ToList();
    await report.MeasureAsync(
        "3) EF Core 10 varsayılanı, aynı 7 elemanlı liste 100 kez",
        Expectation.Exactly(Tekrar),
        () => CalistirAsync(varsayilan, Enumerable.Range(1, Tekrar).Select(_ =>
            (Func<YaziContext, Task<int>>)(db => db.Yazilar.TagWith("C3").Where(y => ayni.Contains(y.Id)).Select(y => y.Id).CountAsync())), 7),
        note: "Liste hiç değişmedi; önbellek değerlere değil sorgunun biçimine göre kapanıyor.");

    await report.MeasureAsync(
        "4) UseParameterizedCollectionMode(Parameter), 7 elemanlı 100 farklı liste",
        Expectation.Exactly(1),
        () => CalistirAsync(tekParametre, YediliListeler(Tekrar).Select(ids =>
            (Func<YaziContext, Task<int>>)(db => db.Yazilar.TagWith("C4").Where(y => ids.Contains(y.Id)).Select(y => y.Id).CountAsync())), 7),
        note: "Liste tek JSON parametresi; SQL metni listeye bağlı değil ve önbelleğe girdi.");

    await report.MeasureAsync(
        "5) UseParameterizedCollectionMode(Constant), 7 elemanlı 100 farklı liste",
        Expectation.Exactly(Tekrar),
        () => CalistirAsync(sabit, YediliListeler(Tekrar).Select(ids =>
            (Func<YaziContext, Task<int>>)(db => db.Yazilar.TagWith("C5").Where(y => ids.Contains(y.Id)).Select(y => y.Id).CountAsync())), 7),
        note: "Değerler metnin içinde; her çalıştırma yeni metin, her çalıştırma yeni üretim.");

    await report.MeasureAsync(
        "6) Varsayılan mod, sorguda EF.Parameter(ids), 7 elemanlı 100 farklı liste",
        Expectation.Exactly(1),
        () => CalistirAsync(varsayilan, YediliListeler(Tekrar).Select(ids =>
            (Func<YaziContext, Task<int>>)(db => db.Yazilar.TagWith("C6").Where(y => EF.Parameter(ids).Contains(y.Id)).Select(y => y.Id).CountAsync())), 7),
        note: "Sorgudaki işaret yalnızca bu listeyi tek JSON parametresine çevirdi; önbellek açık kaldı.");

    return report.Print();
}
finally
{
    await KosAsync(YaziContext.KaldirSql);
}

DbContextOptions<YaziContext> Secenekler(ParameterTranslationMode? mod)
    => new DbContextOptionsBuilder<YaziContext>()
        .UseSqlServer(connectionString, o =>
        {
            if (mod is ParameterTranslationMode secilen)
                o.UseParameterizedCollectionMode(secilen);
        })
        .ReplaceService<IQuerySqlGeneratorFactory, SayanSqlUreticiFabrikasi>()
        .Options;

async Task KosAsync(string komut)
{
    await using var db = new YaziContext(varsayilan);
    await db.Database.ExecuteSqlRawAsync(komut);
}

async Task<int> CalistirAsync(DbContextOptions<YaziContext> secenek, IEnumerable<Func<YaziContext, Task<int>>> sorgular, int beklenenSatir)
{
    await using var db = new YaziContext(secenek);
    SayanSqlUreticiFabrikasi.Sifirla();

    foreach (var sorgu in sorgular)
    {
        var donen = await sorgu(db);
        if (donen != beklenenSatir)
            throw new InvalidOperationException($"{beklenenSatir} satır beklendi, {donen} döndü.");
    }

    return SayanSqlUreticiFabrikasi.Sayi;
}

static IEnumerable<List<int>> YediliListeler(int adet)
    => Enumerable.Range(0, adet).Select(k => Enumerable.Range(k * 7 + 1, 7).ToList());
