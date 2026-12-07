using FurkanTural_Labs_Application.Diagnostics;
using Lab_40_LoggerMessageCost;
using Microsoft.Extensions.Logging;

const int Tekrar = 10_000;
const int Isinma = 1_000;
const int SiparisId = 1001;
const int Adet = 3;

const int NesneBasligi = 16;
const int DiziUzunlukAlani = 8;
const int Referans = 8;
const int KutuluInt = NesneBasligi + 8;

if (!Environment.Is64BitProcess)
    throw new InvalidOperationException("Beklentiler 64 bit nesne düzeniyle hesaplandı; senaryo kurulmadı.");

var ikiArgumanDizisi = NesneBasligi + DiziUzunlukAlani + 2 * Referans;
var yediArgumanDizisi = NesneBasligi + DiziUzunlukAlani + 7 * Referans;
var ikiArguman = ikiArgumanDizisi + 2 * KutuluInt;
var yediArguman = yediArgumanDizisi + 7 * KutuluInt;

var saglayici = new SayanSaglayici();
using var fabrika = LoggerFactory.Create(b => b.AddProvider(saglayici).SetMinimumLevel(LogLevel.Information));
var logger = fabrika.CreateLogger("Lab_40.Siparis");

if (logger.IsEnabled(LogLevel.Debug) || !logger.IsEnabled(LogLevel.Information))
    throw new InvalidOperationException("Debug kapalı, Information açık olmalıydı; senaryo kurulmadı.");

var report = new LabReport(
    title: "Lab_40 — Source-generated logging: bir log çağrısı çağrı noktasında kaç bayt ayırıyor",
    claim: "Aynı kayıt (iki int argüman) farklı yollarla yazılıyor; Debug kapalı, Information açık. Sağlayıcı kaydı " +
           "alıp hiçbir şey yapmıyor, yani ölçülen şey sağlayıcının değil çağrı noktasının maliyeti: 10.000 çağrının " +
           "ayırdığı baytın çağrı başına düşen payı.",
    metric: "Bayt/çağrı");

await report.MeasureAsync(
    "1) LogDebug, Debug kapalı",
    Expectation.Exactly(ikiArguman),
    () => Olc(() => logger.LogDebug(SiparisKayitlari.Sablon, SiparisId, Adet), ulasmali: false),
    note: $"Kayıt hiçbir sağlayıcıya ulaşmadı. Yine de her çağrıda iki elemanlı object[] ({ikiArgumanDizisi} bayt) ve " +
          $"kutulanan iki int ({KutuluInt}'er bayt) ayrıldı; ikisi de metot çağrılmadan, çağıran tarafta oluşuyor.");

await report.MeasureAsync(
    "2) if (IsEnabled) LogDebug, Debug kapalı",
    Expectation.Exactly(0),
    () => Olc(() =>
    {
        if (logger.IsEnabled(LogLevel.Debug))
            logger.LogDebug(SiparisKayitlari.Sablon, SiparisId, Adet);
    }, ulasmali: false),
    note: "Dizi ve kutular if'in içinde kaldı, seviye kapalıyken hiç oluşmadı. Bedeli her çağrı noktasına elle " +
          "yazılan bir koşul.");

await report.MeasureAsync(
    "3) LoggerMessage.Define, Debug kapalı",
    Expectation.Exactly(0),
    () => Olc(() => SiparisKayitlari.TanimliAyrildi(logger, SiparisId, Adet, null), ulasmali: false),
    note: "Define'ın döndürdüğü temsilci önce IsEnabled'a bakıyor; argümanlar int olarak kalıyor. Her kayıt için " +
          "elle bir alan ve şablon yazmak gerekiyor.");

await report.MeasureAsync(
    "4) [LoggerMessage], Debug kapalı",
    Expectation.Exactly(0),
    () => Olc(() => logger.UrunAyrildiAyrinti(SiparisId, Adet), ulasmali: false),
    note: "Üretilen metot IsEnabled denetimiyle başlıyor; 3'teki kalıbı kaynak üreteci derleme sırasında yazdı.");

await report.MeasureAsync(
    "5) LogInformation, kayıt sağlayıcıya ulaştı",
    Expectation.Exactly(ikiArguman),
    () => Olc(() => logger.LogInformation(SiparisKayitlari.Sablon, SiparisId, Adet), ulasmali: true),
    note: "Sağlayıcı kaydı hiç işlemediği için bu sayının tamamı çağrı noktasının: yine dizi ve iki kutu.");

await report.MeasureAsync(
    "6) [LoggerMessage], kayıt sağlayıcıya ulaştı",
    Expectation.Exactly(0),
    () => Olc(() => logger.UrunAyrildi(SiparisId, Adet), ulasmali: true),
    note: "Argümanlar genel (generic) bir yapının içinde, kutulanmadan sağlayıcıya kadar taşındı.");

await report.MeasureAsync(
    "7) LogInformation, yedi argüman",
    Expectation.Exactly(yediArguman),
    () => Olc(() => logger.LogInformation(SiparisKayitlari.YediliSablon, SiparisId, Adet, 4, 12, 87, 205, 9), ulasmali: true),
    note: $"Yedi elemanlı dizi {yediArgumanDizisi} bayt, yedi kutu {7 * KutuluInt} bayt.");

await report.MeasureAsync(
    "8) [LoggerMessage], yedi argüman",
    Expectation.Exactly(0),
    () => Olc(() => logger.SiparisToplandi(SiparisId, Adet, 4, 12, 87, 205, 9), ulasmali: true),
    note: "Define en fazla altı argüman alıyor. Üreteç burada Define yerine kendi yapısını yazdı; sonuç değişmedi.");

return report.Print();

Task<int> Olc(Action cagri, bool ulasmali)
{
    for (var i = 0; i < Isinma; i++)
        cagri();

    saglayici.Ulasan = 0;
    var once = GC.GetAllocatedBytesForCurrentThread();

    for (var i = 0; i < Tekrar; i++)
        cagri();

    var ayrilan = GC.GetAllocatedBytesForCurrentThread() - once;

    var beklenenUlasan = ulasmali ? Tekrar : 0;
    if (saglayici.Ulasan != beklenenUlasan)
        throw new InvalidOperationException(
            $"Sağlayıcıya {saglayici.Ulasan} kayıt ulaştı, {beklenenUlasan} bekleniyordu; senaryo kurulmadı.");

    return Task.FromResult((int)(ayrilan / Tekrar));
}
