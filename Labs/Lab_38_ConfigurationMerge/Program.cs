using FurkanTural_Labs_Application.Diagnostics;
using Lab_38_ConfigurationMerge;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;

const string Yerel = "https://localhost:5001";
const string Canli = "https://www.ornek.com";
const int Yuklemeler = 3;

const string TemelUcAdresli = """
    {
      "Cors": {
        "OnbellekSaniye": 600,
        "IzinliAdresler": [ "https://localhost:5001", "https://hazirlik.ornek.com", "https://test.ornek.com" ]
      }
    }
    """;

const string TemelListesiz = """
    {
      "Cors": {
        "OnbellekSaniye": 600
      }
    }
    """;

const string OrtamTekAdresli = """
    {
      "Cors": {
        "IzinliAdresler": [ "https://www.ornek.com" ]
      }
    }
    """;

const string OrtamBosDizili = """
    {
      "Cors": {
        "IzinliAdresler": []
      }
    }
    """;

var report = new LabReport(
    title: "Lab_38 — Konfigürasyon birleştirme: üretime tek adres yazıldı, liste kaç adres taşıyor",
    claim: "appsettings.json'da izinli adres listesi var; appsettings.Production.json ya da ortam değişkeni onu " +
           "üretim için değiştiriyor. Değişen şey listenin nasıl yazıldığı ve nasıl bağlandığı. Ölçülen şey " +
           "uygulamanın elinde kalan izinli adres sayısı.",
    metric: "Adres");

await report.MeasureAsync(
    "1) Ortam dosyasında tek elemanlı dizi",
    Expectation.Exactly(3),
    () => Olc(TemelUcAdresli, OrtamTekAdresli, null, Canli,
        y => Secenekten<CorsAyarlari>(y, (h, k) => h.Configure<CorsAyarlari>(k.GetSection("Cors")), a => a.IzinliAdresler)),
    note: "Dizi, :0 :1 :2 anahtarlarından ibaret. Ortam dosyası yalnızca :0'ı getirdi ve yalnızca onu ezdi; " +
          ":1 ve :2 temel dosyadan geldi.");

await report.MeasureAsync(
    "2) Ortam değişkeniyle 0. eleman",
    Expectation.Exactly(3),
    () => Olc(TemelUcAdresli, null, Canli, Canli,
        y => Secenekten<CorsAyarlari>(y, (h, k) => h.Configure<CorsAyarlari>(k.GetSection("Cors")), a => a.IzinliAdresler)),
    note: "Cors__IzinliAdresler__0 aynı anahtarı başka bir kaynaktan yazdı. Kaynak değişti, birleştirme kuralı değişmedi.");

await report.MeasureAsync(
    "3) Ortam dosyasında boş dizi",
    Expectation.Exactly(3),
    () => Olc(TemelUcAdresli, OrtamBosDizili, null, Yerel, y =>
    {
        var ortamDosyasi = y.Kok.Providers.Last();
        if (!ortamDosyasi.TryGet("Cors:IzinliAdresler", out var deger) || deger != string.Empty ||
            ortamDosyasi.GetChildKeys([], "Cors:IzinliAdresler").Any())
            throw new InvalidOperationException(
                "Ortam dosyası boş diziyi çocuksuz bir boş metin olarak yazmadı; senaryo kurulmadı.");

        return Secenekten<CorsAyarlari>(y, (h, k) => h.Configure<CorsAyarlari>(k.GetSection("Cors")), a => a.IzinliAdresler);
    }),
    note: "Boş dizi IzinliAdresler anahtarına boş bir değer yazdı; hiçbir çocuk anahtarı silmedi. Üç adresin üçü de " +
          "temel dosyadan geldi.");

await report.MeasureAsync(
    "4) Liste yalnızca ortam dosyasında",
    Expectation.Exactly(1),
    () => Olc(TemelListesiz, OrtamTekAdresli, null, Canli,
        y => Secenekten<CorsAyarlari>(y, (h, k) => h.Configure<CorsAyarlari>(k.GetSection("Cors")), a =>
            a.OnbellekSaniye == 600
                ? a.IzinliAdresler
                : throw new InvalidOperationException(
                    $"OnbellekSaniye {a.OnbellekSaniye} geldi, temel dosyadaki 600 bekleniyordu; senaryo kurulmadı."))),
    note: "Birleşecek ikinci bir liste yok. Temel dosya bölümün geri kalanını vermeye devam ediyor.");

await report.MeasureAsync(
    "5) Sınıfta varsayılan değer",
    Expectation.Exactly(2),
    () => Olc(TemelListesiz, OrtamTekAdresli, null, Yerel,
        y => Secenekten<VarsayilanliCorsAyarlari>(y, (h, k) => h.Configure<VarsayilanliCorsAyarlari>(k.GetSection("Cors")), a => a.IzinliAdresler)),
    note: "Kaynaklar doğru, tek adres var. Bağlayıcı listeyi yeniden kurmadı, sınıfın hazırladığı listeye ekledi.");

await report.MeasureAsync(
    "6) Aynı bölüm iki kez bağlanıyor",
    Expectation.Exactly(2),
    () => Olc(TemelListesiz, OrtamTekAdresli, null, Canli,
        y => Secenekten<CorsAyarlari>(y, (h, k) =>
        {
            h.Configure<CorsAyarlari>(k.GetSection("Cors"));
            h.AddOptions<CorsAyarlari>().BindConfiguration("Cors");
        }, a => a.IzinliAdresler)),
    note: "İki kayıt da aynı örneğin üzerinde sırayla çalıştı. İkincisi ilkinin doldurduğu listeye ekledi.");

await report.MeasureAsync(
    "7) Elle Bind, ortam dosyası üç kez yeniden yüklendi",
    Expectation.Exactly(4),
    () => Olc(TemelListesiz, OrtamTekAdresli, null, Canli, y =>
    {
        var ayarlar = new CorsAyarlari();
        var bolum = y.Kok.GetSection("Cors");
        bolum.Bind(ayarlar);

        var bildirim = 0;
        using var kayit = ChangeToken.OnChange(y.Kok.GetReloadToken, () =>
        {
            bildirim++;
            bolum.Bind(ayarlar);
        });

        for (var i = 0; i < Yuklemeler; i++)
            y.OrtamDosyasiniYenidenYukle();

        if (bildirim != Yuklemeler)
            throw new InvalidOperationException(
                $"{bildirim} değişiklik bildirimi geldi, {Yuklemeler} bekleniyordu; senaryo kurulmadı.");

        return ayarlar.IzinliAdresler;
    }),
    note: "Dosya her yüklendiğinde aynı tek adresi okudu; Bind her seferinde onu var olan listeye ekledi.");

await report.MeasureAsync(
    "8) IOptionsMonitor, ortam dosyası üç kez yeniden yüklendi",
    Expectation.Exactly(1),
    () => Olc(TemelListesiz, OrtamTekAdresli, null, Canli, y =>
    {
        var hizmetler = new ServiceCollection();
        hizmetler.Configure<CorsAyarlari>(y.Kok.GetSection("Cors"));
        using var saglayici = hizmetler.BuildServiceProvider();
        var izleyici = saglayici.GetRequiredService<IOptionsMonitor<CorsAyarlari>>();

        var degisiklik = 0;
        using var dinleyici = izleyici.OnChange(_ => degisiklik++);
        var once = izleyici.CurrentValue;

        for (var i = 0; i < Yuklemeler; i++)
            y.OrtamDosyasiniYenidenYukle();

        var sonra = izleyici.CurrentValue;
        if (degisiklik != Yuklemeler || ReferenceEquals(once, sonra))
            throw new InvalidOperationException(
                $"İzleyici {degisiklik} değişiklik gördü, {Yuklemeler} bekleniyordu; senaryo kurulmadı.");

        return sonra.IzinliAdresler;
    }),
    note: "Aynı üç yükleme, ama her değişiklikte yeni bir örnek kuruldu ve boş listeye bir kez bağlandı.");

return report.Print();

static Task<int> Olc(
    string temel,
    string? ortam,
    string? ortamDegiskeni,
    string beklenenIlk,
    Func<GeciciYapilandirma, IReadOnlyList<string>> oku)
{
    using var yapilandirma = new GeciciYapilandirma(temel, ortam, ortamDegiskeni);
    var adresler = oku(yapilandirma);

    if (adresler.Count == 0 || adresler[0] != beklenenIlk)
        throw new InvalidOperationException(
            $"Listenin ilk adresi {(adresler.Count == 0 ? "yok" : adresler[0])}, {beklenenIlk} bekleniyordu; senaryo kurulmadı.");

    return Task.FromResult(adresler.Count);
}

static IReadOnlyList<string> Secenekten<T>(
    GeciciYapilandirma yapilandirma,
    Action<IServiceCollection, IConfiguration> kaydet,
    Func<T, List<string>> liste)
    where T : class
{
    var hizmetler = new ServiceCollection();
    hizmetler.AddSingleton<IConfiguration>(yapilandirma.Kok);
    kaydet(hizmetler, yapilandirma.Kok);

    using var saglayici = hizmetler.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    return liste(saglayici.GetRequiredService<IOptions<T>>().Value);
}
