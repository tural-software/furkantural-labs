using System.Reflection;
using FurkanTural_Labs_Application.Diagnostics;
using FurkanTural_Labs_Persistence.Registration;
using Lab_53_CollectionTexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

var assembly = Assembly.GetExecutingAssembly();
await using var provider = await LabsHost.StartAsync(assembly);

var connectionString = LabsHost.BuildConfiguration(assembly)
    .GetConnectionString(PersistenceServiceRegistration.ConnectionName)!;

var sayac = new MetinSayaci();
var varsayilan = Secenekler(mod: null);
var tekParametre = Secenekler(ParameterTranslationMode.Parameter);
var sabit = Secenekler(ParameterTranslationMode.Constant);

await KosAsync(YaziContext.OlusturSql);

try
{
    var report = new LabReport(
        title: "Lab_53 — Contains ile Id listesi: aynı LINQ sorgusu için EF Core kaç farklı SQL metni gönderdi",
        claim: "Her senaryo aynı LINQ sorgusunu, Where(y => ids.Contains(y.Id)), farklı Id listeleriyle çalıştırıyor. Değişen " +
               "yalnızca listelerin uzunluğu ve EF Core'un listeyi SQL'e çevirme modu. Ölçülen şey, veritabanına giden komutların " +
               "kaç farklı metin olduğu; bir interceptor her komut metnini kaydediyor.",
        metric: "Metin");

    await report.MeasureAsync(
        "1) EF Core 10 varsayılanı, uzunluğu 1'den 100'e 100 liste",
        Expectation.Exactly(15),
        () => CalistirAsync(varsayilan, "T1", Sekil.Duz, Uzunluklar(1, 100)),
        note: "Liste tek tek parametreye açılıyor ve uzunluk kovaya tamamlanıyor: 1–5 kendi uzunluğunda kalıyor (5 metin), " +
              "6–100 10'un katlarına çıkıyor (10, 20 … 100; 10 metin).");

    await report.MeasureAsync(
        "2) EF Core 10 varsayılanı, 7 elemanlı 100 farklı liste",
        Expectation.Exactly(1),
        () => CalistirAsync(varsayilan, "T2", Sekil.Duz, YediliListeler(100)),
        note: "Değerler değişti, uzunluk değişmedi: her liste 10 parametreye tamamlandı ve aynı metni üretti.");

    await report.MeasureAsync(
        "3) EF Core 10 varsayılanı, uzunluğu 1'den 2.100'e 2.100 liste",
        Expectation.Exactly(81),
        () => CalistirAsync(varsayilan, "T3", Sekil.Duz, Uzunluklar(1, 2100)),
        note: "1–5: 5; 6–150 10'un katları: 15; 151–750 50'nin katları: 12; 751–2.000 100'ün katları: 13; " +
              "2.001–2.070 10'un katları: 7; 2.071–2.098 dolgusuz: 28; 2.099 ve 2.100 tek JSON parametresi: 1. Toplam 81.");

    await report.MeasureAsync(
        "4) UseParameterizedCollectionMode(Parameter), uzunluğu 1'den 100'e 100 liste",
        Expectation.Exactly(1),
        () => CalistirAsync(tekParametre, "T4", Sekil.Duz, Uzunluklar(1, 100)),
        note: "EF Core 8 ve 9'un varsayılanı: liste tek bir JSON parametresi olarak gidiyor ve OPENJSON ile açılıyor.");

    await report.MeasureAsync(
        "5) UseParameterizedCollectionMode(Constant), uzunluğu 1'den 100'e 100 liste",
        Expectation.Exactly(100),
        () => CalistirAsync(sabit, "T5", Sekil.Duz, Uzunluklar(1, 100)),
        note: "Değerler SQL metnine sabit olarak yazılıyor; her liste ayrı bir metin.");

    await report.MeasureAsync(
        "6) UseParameterizedCollectionMode(Constant), 7 elemanlı 100 farklı liste",
        Expectation.Exactly(100),
        () => CalistirAsync(sabit, "T6", Sekil.Duz, YediliListeler(100)),
        note: "Uzunluk aynı ama değerler metnin içinde; 2. senaryonun 1 metni burada 100.");

    await report.MeasureAsync(
        "7) Varsayılan mod, sorguda EF.Parameter(ids), uzunluğu 1'den 100'e 100 liste",
        Expectation.Exactly(1),
        () => CalistirAsync(varsayilan, "T7", Sekil.EfParameter, Uzunluklar(1, 100)),
        note: "Sorgudaki işaret yalnızca bu listeyi tek JSON parametresine çeviriyor.");

    await report.MeasureAsync(
        "8) Varsayılan mod, sorguda EF.Constant(ids), uzunluğu 1'den 100'e 100 liste",
        Expectation.Exactly(100),
        () => CalistirAsync(varsayilan, "T8", Sekil.EfConstant, Uzunluklar(1, 100)),
        note: "Sorgudaki işaret yalnızca bu listeyi sabitlere çeviriyor.");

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
        .AddInterceptors(sayac)
        .Options;

async Task KosAsync(string komut)
{
    await using var db = new YaziContext(varsayilan);
    await db.Database.ExecuteSqlRawAsync(komut);
}

async Task<int> CalistirAsync(DbContextOptions<YaziContext> secenek, string etiket, Sekil sekil, IEnumerable<List<int>> listeler)
{
    await using var db = new YaziContext(secenek);
    sayac.Baslat();

    foreach (var ids in listeler)
    {
        var kaynak = db.Yazilar.TagWith(etiket);
        var sorgu = sekil switch
        {
            Sekil.Duz => kaynak.Where(y => ids.Contains(y.Id)),
            Sekil.EfParameter => kaynak.Where(y => EF.Parameter(ids).Contains(y.Id)),
            _ => kaynak.Where(y => EF.Constant(ids).Contains(y.Id)),
        };

        var donen = await sorgu.Select(y => y.Id).ToListAsync();
        if (donen.Count != ids.Count)
            throw new InvalidOperationException($"{ids.Count} Id istendi, {donen.Count} satır döndü.");
    }

    sayac.Durdur();
    return sayac.FarkliMetin;
}

static IEnumerable<List<int>> Uzunluklar(int ilk, int son)
    => Enumerable.Range(ilk, son - ilk + 1).Select(n => Enumerable.Range(1, n).ToList());

static IEnumerable<List<int>> YediliListeler(int adet)
    => Enumerable.Range(0, adet).Select(k => Enumerable.Range(k * 7 + 1, 7).ToList());

enum Sekil
{
    Duz,
    EfParameter,
    EfConstant,
}
