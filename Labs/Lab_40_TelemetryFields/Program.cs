using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using FurkanTural_Labs_Application.Diagnostics;
using FurkanTural_Labs_Host;
using Lab_40_TelemetryFields;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Compliance.Classification;
using Microsoft.Extensions.Compliance.Redaction;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Trace;

const int AnahtarNo = 40;
const string Alindi = nameof(SiparisKayitlari.SiparisAlindi);
const string Islendi = nameof(SiparisKayitlari.SiparisIslendi);

var anahtar = Enumerable.Range(1, 64).Select(i => (byte)i).ToArray();
var ozet = HMACSHA256.HashData(anahtar, Encoding.Unicode.GetBytes($"{Ornek.Eposta}:{SiparisKayitlari.EpostaEtiketi}"));
var beklenenBelirtec = $"{AnahtarNo}:{Convert.ToBase64String(ozet[..16])}";

await using var redaksiyonsuz = await OrtamKurAsync(redaksiyon: false);
await using var redaksiyonlu = await OrtamKurAsync(redaksiyon: true);

var report = new LabReport(
    title: "Lab_40 — Telemetri: bir sipariş kaydı dışa aktarıcıya hangi alanlarla ulaşıyor",
    claim: "Bir web API'si aynı siparişi farklı yollarla kaydediyor, kayıt bir OpenTelemetry dışa aktarıcısına gidiyor. " +
           "Telemetri sözleşmesi altı alan bekliyor: olay adı, isteğin iz kimliği, siparis.Id, siparis.Tutar, " +
           "siparis.Adet ve e-postanın HMAC belirteci. Ölçülen, bu altı alandan kaçının beklenen değerle ulaştığı.",
    metric: "Sözleşme alanı");

await report.MeasureAsync(
    "1) Klasik, nesne tek yer tutucuda",
    Expectation.Exactly(1),
    () => OlcAsync(redaksiyonlu, "nesne", 1, Alindi, k => Gerekli(k.Alanlar.ContainsKey("Siparis"), "Siparis alanı yok")),
    note: "Nesne 'Siparis' adlı tek alan olarak gitti; değeri nesnenin ToString() metni. Olay adı yok, e-posta ham. " +
          "Yalnızca iz kimliği tuttu; onu da OpenTelemetry o anki Activity'den kendisi ekledi.");

await report.MeasureAsync(
    "2) Klasik, Serilog alışkanlığıyla {@Siparis}",
    Expectation.Exactly(1),
    () => OlcAsync(redaksiyonlu, "ayristir", 2, Alindi, k => Gerekli(k.Alanlar.ContainsKey("@Siparis"), "@Siparis alanı yok")),
    note: "Microsoft.Extensions.Logging @ işaretini ayrıştırma isteği saymıyor; alanın adı '@Siparis' oldu, nesne yine " +
          "tek parça gitti.");

await report.MeasureAsync(
    "3) Klasik, alanlar tek tek ve EventId elle",
    Expectation.Exactly(5),
    () => OlcAsync(redaksiyonlu, "elle", 3, Alindi, k => Gerekli(Alan(k, SiparisKayitlari.EpostaEtiketi) == Ornek.Eposta, "e-posta ham gelmedi")),
    note: "Sözleşmenin adları şablona tek tek yazıldı ve olay kimliği elle verildi; beş alan tuttu. EnableRedaction " +
          "açık olduğu hâlde e-posta ham gitti: klasik çağrı veri sınıfını taşımıyor, redaktör neyi gizleyeceğini bilmiyor.");

await report.MeasureAsync(
    "4) [LoggerMessage], EnableRedaction yok",
    Expectation.Exactly(5),
    () => OlcAsync(redaksiyonsuz, "uretec", 4, Alindi, k => Gerekli(!k.Alanlar.ContainsKey(SiparisKayitlari.EpostaEtiketi), "e-posta alanı geldi")),
    note: "[LogProperties] siparişi siparis.Id, siparis.Tutar ve siparis.Adet olarak açtı, olay adı metot adından geldi. " +
          "[KisiselVeri] işaretli e-posta ise kayda hiç girmedi: sınıflandırılmış alanı yalnızca EnableRedaction'ın " +
          "kurduğu kaydedici okuyor. Sızıntı yok, ama sözleşmenin alanı da yok.");

await report.MeasureAsync(
    "5) [LoggerMessage], EnableRedaction + HMAC",
    Expectation.Exactly(6),
    () => OlcAsync(redaksiyonlu, "uretec", 5, Alindi),
    note: "Aynı metot, redaksiyon açık. E-posta yerine HMAC belirteci gitti: aynı e-posta her kayıtta aynı belirteci " +
          "veriyor, e-postanın kendisi süreçten çıkmıyor.");

await report.MeasureAsync(
    "6) Kuyruk + BackgroundService, iz bağlamı taşınmadı",
    Expectation.Exactly(5),
    () => OlcAsync(redaksiyonlu, "kuyruk", 6, Islendi, k => Gerekli(k.IzKimligi == default, "iz kimliği boş değil")),
    note: "İstek işi Channel'a yazıp 202 döndü; kaydı arka plan işçisi yazdı. İşçide Activity yok, iz kimliği sıfır: " +
          "kayıt, onu doğuran istekle ilişkilendirilemiyor.");

await report.MeasureAsync(
    "7) Kuyruk + BackgroundService, iz bağlamı taşındı",
    Expectation.Exactly(6),
    () => OlcAsync(redaksiyonlu, "kuyruk-baglamli", 7, Islendi),
    note: "İstek Activity.Current.Context'i iş emrine koydu, işçi bu bağlamı ebeveyn yaparak bir Activity başlattı. " +
          "İşçinin kaydı isteğin iz kimliğini taşıdı.");

return report.Print();

async Task<Ortam> OrtamKurAsync(bool redaksiyon)
{
    var aktarici = new BellekAktarici(SiparisKayitlari.Kategori);

    var uygulama = await LabsWebHost.StartAsync(
        app => app.MapPost("/siparis/{yol}", (string yol, ILoggerFactory fabrika, SiparisKuyrugu kuyruk, HttpResponse yanit) =>
        {
            yanit.Headers["X-Iz"] = Activity.Current?.TraceId.ToHexString() ?? "yok";

            var logger = fabrika.CreateLogger(SiparisKayitlari.Kategori);
            var siparis = Ornek.Siparis;

            switch (yol)
            {
                case "nesne":
                    logger.LogInformation("Sipariş alındı: {Siparis}, {Eposta}", siparis, Ornek.Eposta);
                    break;
                case "ayristir":
                    logger.LogInformation("Sipariş alındı: {@Siparis}, {Eposta}", siparis, Ornek.Eposta);
                    break;
                case "elle":
                    logger.LogInformation(
                        new EventId(1, Alindi),
                        "Sipariş {siparis.Id} alındı: {siparis.Tutar} TL, {siparis.Adet} ürün, {kullanici.eposta}",
                        siparis.Id, siparis.Tutar, siparis.Adet, Ornek.Eposta);
                    break;
                case "uretec":
                    logger.SiparisAlindi(siparis, Ornek.Eposta);
                    break;
                case "kuyruk":
                    kuyruk.Emirler.Writer.TryWrite(new IsEmri(siparis, Ornek.Eposta, default));
                    break;
                case "kuyruk-baglamli":
                    kuyruk.Emirler.Writer.TryWrite(new IsEmri(siparis, Ornek.Eposta, Activity.Current?.Context ?? default));
                    break;
                default:
                    return Results.NotFound();
            }

            return Results.Accepted();
        }),
        builder =>
        {
            builder.Logging.AddFilter("Microsoft", LogLevel.Warning);
            builder.Logging.AddOpenTelemetry(o => o.AddProcessor(new SimpleLogRecordExportProcessor(aktarici)));
            builder.Services.AddOpenTelemetry().WithTracing(t => t.AddSource("Microsoft.AspNetCore", SiparisIsleyici.Kaynak.Name));
            builder.Services.AddSingleton<SiparisKuyrugu>();
            builder.Services.AddHostedService<SiparisIsleyici>();

            if (redaksiyon)
            {
                builder.Logging.EnableRedaction();
                builder.Services.AddRedaction(r => r.SetHmacRedactor(
                    o =>
                    {
                        o.Key = Convert.ToBase64String(anahtar);
                        o.KeyId = AnahtarNo;
                    },
                    new DataClassificationSet(Siniflandirma.KisiselVeri)));
            }
        });

    return new Ortam(uygulama, aktarici, uygulama.Services.GetRequiredService<SiparisKuyrugu>());
}

async Task<int> OlcAsync(Ortam ortam, string yol, int senaryo, string beklenenOlay, Action<AktarilanKayit>? denetim = null)
{
    ortam.Aktarici.Temizle();

    var iz = ActivityTraceId.CreateFromString($"4bf92f3577b34da6a3ce929d0e0e47{senaryo:x2}");
    using var istek = new HttpRequestMessage(HttpMethod.Post, $"/siparis/{yol}");
    istek.Headers.Add("traceparent", $"00-{iz.ToHexString()}-b7ad6b7169203331-01");

    using var yanit = await ortam.Uygulama.Client.SendAsync(istek);
    var gorulenIz = yanit.Headers.TryGetValues("X-Iz", out var degerler) ? degerler.Single() : "yok";

    if (yanit.StatusCode != HttpStatusCode.Accepted || gorulenIz != iz.ToHexString())
        throw new InvalidOperationException(
            $"{yol} isteği {(int)yanit.StatusCode} döndü ve iz kimliği {gorulenIz} görüldü; senaryo kurulmadı.");

    if (yol.StartsWith("kuyruk", StringComparison.Ordinal))
    {
        using var zaman = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var islenen = await ortam.Kuyruk.Islenenler.Reader.ReadAsync(zaman.Token);
        if (islenen != Ornek.Siparis.Id)
            throw new InvalidOperationException($"İşçi {islenen} numaralı işi bitirdi; senaryo kurulmadı.");
    }

    var kayitlar = ortam.Aktarici.Kayitlar;
    if (kayitlar.Count != 1)
        throw new InvalidOperationException(
            $"{yol} yolunda dışa aktarıcıya {kayitlar.Count} kayıt ulaştı, 1 bekleniyordu; senaryo kurulmadı.");

    var kayit = kayitlar[0];
    denetim?.Invoke(kayit);

    bool[] sozlesme =
    [
        kayit.OlayAdi == beklenenOlay,
        kayit.IzKimligi == iz,
        Alan(kayit, "siparis.Id") == Ornek.Siparis.Id.ToString(CultureInfo.InvariantCulture),
        Alan(kayit, "siparis.Tutar") == Ornek.Siparis.Tutar.ToString(CultureInfo.InvariantCulture),
        Alan(kayit, "siparis.Adet") == Ornek.Siparis.Adet.ToString(CultureInfo.InvariantCulture),
        Alan(kayit, SiparisKayitlari.EpostaEtiketi) == beklenenBelirtec,
    ];

    return sozlesme.Count(tuttu => tuttu);
}

static string? Alan(AktarilanKayit kayit, string ad) => kayit.Alanlar.GetValueOrDefault(ad);

static void Gerekli(bool kosul, string aciklama)
{
    if (!kosul)
        throw new InvalidOperationException($"{aciklama}; senaryo kurulmadı.");
}

sealed record Ortam(LabApp Uygulama, BellekAktarici Aktarici, SiparisKuyrugu Kuyruk) : IAsyncDisposable
{
    public ValueTask DisposeAsync() => Uygulama.DisposeAsync();
}
