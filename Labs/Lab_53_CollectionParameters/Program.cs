using System.Linq.Expressions;
using System.Reflection;
using FurkanTural_Labs_Application.Diagnostics;
using FurkanTural_Labs_Persistence.Registration;
using Lab_53_CollectionParameters;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

var assembly = Assembly.GetExecutingAssembly();
await using var provider = await LabsHost.StartAsync(assembly);

var connectionString = LabsHost.BuildConfiguration(assembly)
    .GetConnectionString(PersistenceServiceRegistration.ConnectionName)!;

var sayac = new ParametreSayaci();
var varsayilan = Secenekler(mod: null);
var tekParametre = Secenekler(ParameterTranslationMode.Parameter);
var sabit = Secenekler(ParameterTranslationMode.Constant);

var tumSatirlar = Enumerable.Range(1, YaziContext.SatirSayisi)
    .Select(n => new Yazi { Id = n, KategoriId = n % 10, YazarId = n % 100 })
    .ToList();

await KosAsync(YaziContext.OlusturSql);

try
{
    var report = new LabReport(
        title: "Lab_53 — Contains ile Id listesi: tek sorgu için veritabanına kaç parametre gitti",
        claim: "Her senaryo kendi SQL Server tablosuna Contains içeren tek bir sorgu gönderiyor. Değişen listenin uzunluğu, " +
               "sorgudaki öteki koşullar ve EF Core'un listeyi SQL'e çevirme modu. Ölçülen şey, giden komutun parametre sayısı; " +
               "bir interceptor her komutu kaydediyor.",
        metric: "Parametre");

    var yedi = Liste(7);
    await report.MeasureAsync(
        "1) 7 elemanlı liste",
        Expectation.Exactly(10),
        () => OlcAsync(varsayilan, "P1", y => yedi.Contains(y.Id)),
        note: "6–150 arası uzunluk 10'un katına tamamlanıyor: 7 değer + son değerin 3 tekrarı.");

    var onBir = Liste(11);
    await report.MeasureAsync(
        "2) 11 elemanlı liste",
        Expectation.Exactly(20),
        () => OlcAsync(varsayilan, "P2", y => onBir.Contains(y.Id)),
        note: "11, bir sonraki 10'un katına, 20'ye çıktı: 9 dolgu parametresi.");

    var yuzElliBir = Liste(151);
    await report.MeasureAsync(
        "3) 151 elemanlı liste",
        Expectation.Exactly(200),
        () => OlcAsync(varsayilan, "P3", y => yuzElliBir.Contains(y.Id)),
        note: "151–750 arası kova 50: 151 → 200; 49 dolgu.");

    var ikiBinBir = Liste(2001);
    await report.MeasureAsync(
        "4) 2.001 elemanlı liste",
        Expectation.Exactly(2010),
        () => OlcAsync(varsayilan, "P4", y => ikiBinBir.Contains(y.Id)),
        note: "2.000'i aşınca kova 100'den 10'a iniyor: 2.001 → 2.010. Kova 100 kalsaydı 2.100 olur, sınırı aşardı.");

    var sinir = Liste(2098);
    await report.MeasureAsync(
        "5) 2.098 elemanlı liste",
        Expectation.Exactly(2098),
        () => OlcAsync(varsayilan, "P5", y => sinir.Contains(y.Id)),
        note: "2.071–2.098 arası dolgu yok. SQL Server komut başına 2.100 parametre kabul ediyor, EF Core 2.098'de duruyor.");

    var sinirUstu = Liste(2099);
    await report.MeasureAsync(
        "6) 2.099 elemanlı liste",
        Expectation.Exactly(1),
        () => OlcAsync(varsayilan, "P6", y => sinirUstu.Contains(y.Id)),
        note: "Sınır aşıldı: liste tek bir JSON parametresine döndü ve OPENJSON ile açıldı.");

    await report.MeasureAsync(
        "7) Aynı 7 elemanlı liste iki sıradan sütunda",
        Expectation.Exactly(10),
        () => OlcAsync(varsayilan, "P7", y => yedi.Contains(y.KategoriId) || yedi.Contains(y.YazarId)),
        note: "İki int sütun aynı tür eşlemesini kullanıyor; EF Core listeyi bir kez açtı ve iki IN'de aynı 10 parametreyi kullandı.");

    await report.MeasureAsync(
        "8) Aynı 7 elemanlı liste anahtar sütunda ve sıradan bir sütunda",
        Expectation.Exactly(20),
        () => OlcAsync(varsayilan, "P8", y => yedi.Contains(y.Id) || yedi.Contains(y.KategoriId)),
        note: "Anahtar sütunun tür eşlemesi ayrı bir nesne ve sıradan int sütunun eşlemesine eşit sayılmıyor; liste iki kez açıldı: 10 + 10.");

    var birinci = Liste(1050);
    var ikinci = Liste(1050);
    await report.MeasureAsync(
        "9) İki ayrı 1.050 elemanlı liste",
        Expectation.Exactly(2),
        () => OlcAsync(varsayilan, "P9", y => birinci.Contains(y.Id) || ikinci.Contains(y.KategoriId)),
        note: "Her biri 1.100'e tamamlanınca toplam 2.200 oluyor; sınır sorgunun toplamına bakıyor ve iki liste de JSON'a döndü.");

    var haric = 3;
    await report.MeasureAsync(
        "10) 2.098 elemanlı liste + bir skaler koşul",
        Expectation.Exactly(2),
        () => OlcAsync(varsayilan, "P10", y => sinir.Contains(y.Id) && y.KategoriId != haric),
        note: "5. senaryonun listesi tek başına sığıyordu; yanına eklenen tek parametre toplamı 2.099'a çıkardı. " +
              "Liste JSON'a döndü: 1 JSON + 1 skaler.");

    await report.MeasureAsync(
        "11) UseParameterizedCollectionMode(Constant), 7 elemanlı liste",
        Expectation.Exactly(0),
        () => OlcAsync(sabit, "P11", y => yedi.Contains(y.Id)),
        note: "Değerler metne sabit olarak yazıldı; komutta parametre yok.");

    await report.MeasureAsync(
        "12) UseParameterizedCollectionMode(Parameter), 7 elemanlı liste",
        Expectation.Exactly(1),
        () => OlcAsync(tekParametre, "P12", y => yedi.Contains(y.Id)),
        note: "EF Core 8 ve 9'un varsayılanı: uzunluk ne olursa olsun tek JSON parametresi.");

    await report.MeasureAsync(
        "13) Aynı sorgu önce varsayılan modla çalıştı, sonra Parameter moduyla",
        Expectation.Exactly(10),
        async () =>
        {
            await OlcAsync(varsayilan, "P13", y => yedi.Contains(y.Id));
            return await OlcAsync(tekParametre, "P13", y => yedi.Contains(y.Id));
        },
        note: "Mod, derlenmiş sorgu önbelleğinin anahtarında yok ve yeni bir iç servis sağlayıcı da açtırmıyor. " +
              "İkinci çalıştırma ilkinin derlenmiş sorgusunu kullandı; 12. senaryonun 1'i yerine 10.");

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

async Task<int> OlcAsync(DbContextOptions<YaziContext> secenek, string etiket, Expression<Func<Yazi, bool>> kosul)
{
    await using var db = new YaziContext(secenek);
    sayac.Baslat();
    var donen = await db.Yazilar.TagWith(etiket).Where(kosul).Select(y => y.Id).ToListAsync();
    sayac.Durdur();

    var beklenen = tumSatirlar.Count(kosul.Compile());
    if (donen.Count != beklenen)
        throw new InvalidOperationException($"{etiket}: {beklenen} satır beklendi, {donen.Count} döndü.");

    if (sayac.Parametreler.Count != 1)
        throw new InvalidOperationException($"{etiket}: tek komut beklendi, {sayac.Parametreler.Count} komut gitti.");

    return sayac.Parametreler[0];
}

static List<int> Liste(int uzunluk) => Enumerable.Range(1, uzunluk).ToList();
