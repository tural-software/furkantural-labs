using System.Security.Cryptography;
using System.Text;
using FurkanTural_Labs_Application.Diagnostics;
using Lab_41_GeneratorCost;
using Microsoft.Extensions.Compliance.Classification;
using Microsoft.Extensions.Compliance.Redaction;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

const int Tekrar = 10_000;
const int Isinma = 1_000;
const int AnahtarNo = 41;

const int NesneBasligi = 16;
const int DiziUzunlukAlani = 8;
const int Referans = 8;
const int KutuluInt = NesneBasligi + 8;
const int KutuluDecimal = NesneBasligi + 16;
const int MetinSabitKismi = NesneBasligi + 4 + 2;
const int IlkKapasite = 3;
const int SiniflandirmaDegeri = 2 * Referans;

if (!Environment.Is64BitProcess)
    throw new InvalidOperationException("Beklentiler 64 bit nesne düzeniyle hesaplandı; senaryo kurulmadı.");

var kumeNesnesi = Hizala(NesneBasligi + Referans + 4);
var hashSetNesnesi = Hizala(NesneBasligi + 3 * Referans + 8 + 4 * 4);
var kovaDizisi = Hizala(NesneBasligi + DiziUzunlukAlani + IlkKapasite * 4);
var girdiDizisi = Hizala(NesneBasligi + DiziUzunlukAlani + IlkKapasite * (4 + 4 + SiniflandirmaDegeri));
var siniflandirmaKumesi = kumeNesnesi + hashSetNesnesi + kovaDizisi + girdiDizisi;
var kutuluLogValues = Hizala(NesneBasligi + Referans + 4 + 4);

var paket = typeof(LoggerMessageState).Assembly.GetName().Version
    ?? throw new InvalidOperationException("Telemetri paketinin sürümü okunamadı; senaryo kurulmadı.");
var kumeHerCagrida = paket.Major < 11;
var siniflandirmaBedeli = kumeHerCagrida ? siniflandirmaKumesi : 0;
var paketNotu = $"Microsoft.Extensions.Telemetry.Abstractions {paket.Major}.{paket.Minor}";

var anahtar = Enumerable.Range(1, 64).Select(i => (byte)i).ToArray();
var ozet = HMACSHA256.HashData(anahtar, Encoding.Unicode.GetBytes($"{Ornek.Eposta}:{SiparisKayitlari.EpostaEtiketi}"));
var beklenenBelirtec = $"{AnahtarNo}:{Convert.ToBase64String(ozet[..16])}";
var belirtecMetni = Hizala(MetinSabitKismi + 2 * beklenenBelirtec.Length);

var duzSaglayici = new SayanSaglayici();
using var duzFabrika = LoggerFactory.Create(b => b.AddProvider(duzSaglayici).SetMinimumLevel(LogLevel.Information));
var duz = duzFabrika.CreateLogger(SiparisKayitlari.Kategori);

var genisSaglayici = new SayanSaglayici();
var servisler = new ServiceCollection();
servisler.AddLogging(b => b.AddProvider(genisSaglayici).SetMinimumLevel(LogLevel.Information).EnableRedaction());
servisler.AddRedaction(r => r.SetHmacRedactor(
    o =>
    {
        o.Key = Convert.ToBase64String(anahtar);
        o.KeyId = AnahtarNo;
    },
    new DataClassificationSet(Siniflandirma.KisiselVeri)));
await using var saglayicilar = servisler.BuildServiceProvider();
var genis = saglayicilar.GetRequiredService<ILoggerFactory>().CreateLogger(SiparisKayitlari.Kategori);

if (duz.IsEnabled(LogLevel.Debug) || !duz.IsEnabled(LogLevel.Information))
    throw new InvalidOperationException("Debug kapalı, Information açık olmalıydı; senaryo kurulmadı.");

var report = new LabReport(
    title: $"Lab_41 — Telemetri paketine geçince bir log çağrısı kaç bayt ayırıyor ({paketNotu})",
    claim: "Projede Microsoft.Extensions.Telemetry.Abstractions var; [LoggerMessage] metotlarını yerleşik üreteç değil " +
           "Microsoft.Gen.Logging yazıyor. Aynı kayıtlar farklı parametre türleriyle, düz kaydedici ve EnableRedaction'ın " +
           "kurduğu kaydedici üzerinden yazılıyor. Sağlayıcı kaydı alıyor, istenirse alanların değerini bir dışa aktarıcı " +
           "gibi metne çeviriyor. Ölçülen, 10.000 çağrının ayırdığı baytın çağrı başına düşen payı.",
    metric: "Bayt/çağrı");

await report.MeasureAsync(
    "1) LoggerMessage.Define, iki int",
    Expectation.Exactly(0),
    () => Olc(duz, duzSaglayici, () => SiparisKayitlari.TanimliAyrildi(duz, Ornek.Siparis.Id, Ornek.Siparis.Adet, null), ulasmali: true),
    note: "Yerleşik üretecin altı argümana kadar yazdığı kalıp bu; Lab_40'ta [LoggerMessage] ile aynı sonucu verdi. " +
          "Argümanlar genel bir yapının içinde, kutulanmadan sağlayıcıya ulaştı.");

await report.MeasureAsync(
    "2) [LoggerMessage], iki int, Debug kapalı",
    Expectation.Exactly(0),
    () => Olc(duz, duzSaglayici, () => duz.UrunAyrildiAyrinti(Ornek.Siparis.Id, Ornek.Siparis.Adet), ulasmali: false),
    note: "Üretilen metot seviyeye bakıp ilk satırda döndü; değerler hiçbir yere yazılmadı.");

await report.MeasureAsync(
    "3) [LoggerMessage], iki int",
    Expectation.Exactly(2 * KutuluInt),
    () => Olc(duz, duzSaglayici, () => duz.UrunAyrildi(Ornek.Siparis.Id, Ornek.Siparis.Adet), ulasmali: true,
        durum: typeof(LoggerMessageState)),
    note: $"Durum nesnesi iş parçacığına özgü ve yeniden kullanılıyor; ayrılan yalnızca iki kutu ({KutuluInt}'er bayt). " +
          "Değerler KeyValuePair<string, object?> dizisine yazılırken kutulandı.");

await report.MeasureAsync(
    "4) [LoggerMessage], iki string",
    Expectation.Exactly(0),
    () => Olc(duz, duzSaglayici, () => duz.MusteriBilgilendirildi(Ornek.Kanal, Ornek.SablonAdi), ulasmali: true,
        durum: typeof(LoggerMessageState)),
    note: "string zaten bir referans; diziye kutulanmadan girdi.");

await report.MeasureAsync(
    "5) [LogProperties], int + decimal + int",
    Expectation.Exactly(KutuluInt + KutuluDecimal + KutuluInt),
    () => Olc(duz, duzSaglayici, () => duz.SiparisAlindi(Ornek.Siparis), ulasmali: true, durum: typeof(LoggerMessageState)),
    note: $"Sipariş nesnesi bir kez, ölçümden önce oluşturuldu. Üç özellik üç alana açılırken kutulandı: iki int " +
          $"({KutuluInt}'er bayt) ve bir decimal ({KutuluDecimal} bayt).");

await report.MeasureAsync(
    "6) EnableRedaction'lı kaydedici, iki int",
    Expectation.Exactly(2 * KutuluInt),
    () => Olc(genis, genisSaglayici, () => genis.UrunAyrildi(Ornek.Siparis.Id, Ornek.Siparis.Adet), ulasmali: true,
        durumAdi: "ModernTagJoiner"),
    note: "Kayıt ExtendedLogger'dan geçti; alanları sağlayıcıya iş parçacığına özgü bir birleştiriciyle taşıdı. " +
          "Kaydedicinin kendisi çağrı başına bir şey ayırmadı; ayrılan yine iki kutu.");

await report.MeasureAsync(
    "7) Sınıflandırılmış e-posta, düz kaydedici",
    Expectation.Exactly(siniflandirmaBedeli),
    () => Olc(duz, duzSaglayici, () => duz.OnayGonderildiGizli(Ornek.Eposta), ulasmali: true, durum: typeof(LoggerMessageState)),
    note: kumeHerCagrida
        ? "Üretilen kod her çağrıda new DataClassificationSet(...) kuruyor: küme nesnesi " +
          $"{kumeNesnesi}, içindeki HashSet {hashSetNesnesi}, {IlkKapasite} kovalık int dizisi {kovaDizisi}, " +
          $"{IlkKapasite} girdilik dizi {girdiDizisi} bayt. Redaksiyon kurulu değil, kayıt e-postasız gitti; bedel yine ödendi."
        : "11.0 üreteci kümeyi sınıfın statik bir alanında bir kez kuruyor; çağrı noktasında ayrılan bir şey kalmadı.");

await report.MeasureAsync(
    "8) Sınıflandırılmış e-posta, değer okunmadı",
    Expectation.Exactly(siniflandirmaBedeli),
    () => Olc(genis, genisSaglayici, () => genis.OnayGonderildiGizli(Ornek.Eposta), ulasmali: true, durumAdi: "ModernTagJoiner"),
    note: (kumeHerCagrida ? "Aynı küme, bu kez EnableRedaction'lı kaydedicide. " : "EnableRedaction'lı kaydedici. ") +
          "Kayda belirteç değil, havuzdan alınan bir JustInTimeRedactor konuldu; sağlayıcı değeri okumadığı için " +
          "HMAC hiç hesaplanmadı.");

await report.MeasureAsync(
    "9) Düz e-posta, değer okundu",
    Expectation.Exactly(0),
    () => Olc(genis, genisSaglayici, () => genis.OnayGonderildi(Ornek.Eposta), ulasmali: true, oku: true,
        okunmali: Ornek.Eposta),
    note: "Sağlayıcı alanı bir dışa aktarıcı gibi metne çevirdi; e-posta zaten string olduğu için kendisi döndü.");

await report.MeasureAsync(
    "10) Sınıflandırılmış e-posta, değer okundu",
    Expectation.Exactly(siniflandirmaBedeli + belirtecMetni),
    () => Olc(genis, genisSaglayici, () => genis.OnayGonderildiGizli(Ornek.Eposta), ulasmali: true, oku: true,
        okunmali: beklenenBelirtec),
    note: $"Değer okununca redaktör çalıştı: HMAC yığında hesaplandı, eklenen yalnızca " +
          $"{beklenenBelirtec.Length} karakterlik belirteç metni ({belirtecMetni} bayt). Bu kısım çağrı noktasında " +
          "değil, değeri okuyan yerde ödendi.");

await report.MeasureAsync(
    "11) LoggerMessage.Define, EnableRedaction'lı kaydedici",
    Expectation.Exactly(2 * kutuluLogValues),
    () => Olc(genis, genisSaglayici, () => SiparisKayitlari.TanimliAyrildi(genis, Ornek.Siparis.Id, Ornek.Siparis.Adet, null),
        ulasmali: true, durumAdi: "LegacyTagJoiner"),
    note: "1'deki kalıp bu kez ExtendedLogger'da. Durum LoggerMessageState olmadığı için eski yola düştü; Define'ın " +
          $"LogValues<int, int> yapısı iki kez kutulandı ({kutuluLogValues}'er bayt): birleştiricinin State alanına " +
          "yazılırken ve IReadOnlyList olarak sınanırken.");

return report.Print();

Task<int> Olc(
    ILogger logger, SayanSaglayici saglayici, Action cagri, bool ulasmali,
    Type? durum = null, string? durumAdi = null, bool oku = false, string? okunmali = null)
{
    saglayici.DegerleriOku = oku;

    for (var i = 0; i < Isinma; i++)
        cagri();

    saglayici.Ulasan = 0;
    saglayici.SonDurumTuru = null;
    saglayici.SonOkunanEposta = null;
    var once = GC.GetAllocatedBytesForCurrentThread();

    for (var i = 0; i < Tekrar; i++)
        cagri();

    var ayrilan = GC.GetAllocatedBytesForCurrentThread() - once;
    saglayici.DegerleriOku = false;

    var beklenenUlasan = ulasmali ? Tekrar : 0;
    if (saglayici.Ulasan != beklenenUlasan)
        throw new InvalidOperationException(
            $"Sağlayıcıya {saglayici.Ulasan} kayıt ulaştı, {beklenenUlasan} bekleniyordu; senaryo kurulmadı.");

    if (durum is not null && saglayici.SonDurumTuru != durum)
        throw new InvalidOperationException(
            $"Sağlayıcı {saglayici.SonDurumTuru} durumu aldı, {durum} bekleniyordu; senaryo kurulmadı.");

    if (durumAdi is not null && saglayici.SonDurumTuru?.Name != durumAdi)
        throw new InvalidOperationException(
            $"Sağlayıcı {saglayici.SonDurumTuru?.Name} durumu aldı, {durumAdi} bekleniyordu; senaryo kurulmadı.");

    if (okunmali is not null && saglayici.SonOkunanEposta != okunmali)
        throw new InvalidOperationException(
            $"Sağlayıcı e-posta alanını '{saglayici.SonOkunanEposta}' olarak okudu, '{okunmali}' bekleniyordu; senaryo kurulmadı.");

    return Task.FromResult((int)(ayrilan / Tekrar));
}

static int Hizala(int bayt) => (bayt + 7) / 8 * 8;
