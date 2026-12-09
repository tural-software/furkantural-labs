using System.Diagnostics;
using System.Net;
using FurkanTural_Labs_Application.Diagnostics;
using FurkanTural_Labs_Host;
using Lab_41_RequestBuffer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.Buffering;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.Buffering;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Trace;

const int AdimSayisi = 10;
const int A = 1;
const int B = 2;
const string Adim = nameof(Kayitlar.AdimIslendi);
var hataOncesiBekleme = TimeSpan.FromMilliseconds(50);
var kaynak = new ActivitySource("Lab_41.Siparis");

var tamponsuz = new Lazy<Task<Kosu>>(() => KosAsync(Kurulum.Tamponsuz, eszamanli: true));
var globalYalniz = new Lazy<Task<Kosu>>(() => KosAsync(Kurulum.Global, eszamanli: false));
var global = new Lazy<Task<Kosu>>(() => KosAsync(Kurulum.Global, eszamanli: true));
var istekBasina = new Lazy<Task<Kosu>>(() => KosAsync(Kurulum.IstekBasina, eszamanli: true));

var report = new LabReport(
    title: "Lab_41 — İstek tamponu: hatalı bir isteğin dökümü kimin kayıtlarını, hangi izle dışarı çıkarıyor",
    claim: $"Bir web API'sinde sağlıklı A ile hatalı B aynı anda işleniyor. İkisi de alt bir etkinliğin içinde {AdimSayisi} " +
           $"Debug kaydı yazıyor; A bir Information ile bitiyor, B {hataOncesiBekleme.TotalMilliseconds:0} ms sonra bir Error " +
           $"yazıp tamponu döküyor. Aynı süreçte, hiçbir isteğe ait olmayan bir işçi {MutabakatIscisi.AdimSayisi} Debug kaydı " +
           "yazmış. Değişen şey tampon: yok, AddGlobalBuffer, AddPerIncomingRequestBuffer. Ölçülen, OpenTelemetry dışa " +
           "aktarıcısına ulaşan kayıt sayısı.",
    metric: "Kayıt");

await report.MeasureAsync(
    "1) Global tampon, A tek başına: A'dan çıkan",
    Expectation.Exactly(1),
    async () => (await globalYalniz.Value).Say(k => k.SiparisNo == A),
    note: $"A'nın {AdimSayisi} Debug kaydı tampona girdi, kimse dökmedi. Dışarı yalnızca Information çıktı.");

await report.MeasureAsync(
    "2) Global tampon, A + hatalı B: A'dan çıkan",
    Expectation.Exactly(AdimSayisi + 1),
    async () => (await global.Value).Say(k => k.SiparisNo == A),
    note: $"B'nin Flush() çağrısı A'nın {AdimSayisi} Debug kaydını da döktü. Global tampon kayıtları kategori başına " +
          "kuyruklarda tutuyor, ama Flush() bütün kuyrukları döküyor; isteği ayıran bir şey yok.");

await report.MeasureAsync(
    "3) Global tampon: A'nın Debug kayıtlarından B'nin izini taşıyan",
    Expectation.Exactly(AdimSayisi),
    async () =>
    {
        var kosu = await global.Value;
        return kosu.Say(k => k.SiparisNo == A && k.OlayAdi == Adim && k.Iz == kosu.BIzi);
    },
    note: "OpenTelemetry iz kimliğini kaydın sağlayıcıya ulaştığı andaki Activity.Current'tan alıyor. Dökülen kayıt " +
          "sağlayıcıya B'nin isteğinde ulaştı; A'nın kayıtları B'nin izine yazıldı.");

await report.MeasureAsync(
    "4) İstek tamponu, A + hatalı B: A'dan çıkan",
    Expectation.Exactly(1),
    async () => (await istekBasina.Value).Say(k => k.SiparisNo == A),
    note: $"A'nın {AdimSayisi} Debug kaydı A'nın kendi tamponundaydı; B'nin dökümü ona dokunmadı. A dökülmeden bitti, " +
          "tamponu istekle birlikte atıldı.");

await report.MeasureAsync(
    "5) İstek tamponu: B'den çıkan",
    Expectation.Exactly(AdimSayisi + 1),
    async () => (await istekBasina.Value).Say(k => k.SiparisNo == B),
    note: $"B'nin {AdimSayisi} Debug kaydı döküldü, Error tampona hiç girmedi.");

await report.MeasureAsync(
    "6) İstek tamponu: istek dışındaki işçiden çıkan",
    Expectation.Exactly(MutabakatIscisi.AdimSayisi),
    async () => (await istekBasina.Value).Say(k => k.Kategori == Kayitlar.MutabakatKategorisi),
    note: "AddPerIncomingRequestBuffer aynı kurallarla bir global tampon da kuruyor; HttpContext'i olmayan kayıt oraya " +
          "giriyor. PerRequestLogBuffer.Flush() isteğin tamponundan sonra global tamponu da döktü.");

await report.MeasureAsync(
    "7) İstek tamponu: işçinin kayıtlarından B'nin izini taşıyan",
    Expectation.Exactly(MutabakatIscisi.AdimSayisi),
    async () =>
    {
        var kosu = await istekBasina.Value;
        return kosu.Say(k => k.Kategori == Kayitlar.MutabakatKategorisi && k.Iz == kosu.BIzi);
    },
    note: "Hiçbir isteğe ait olmayan kayıtlar, onları döken isteğin izine yazıldı.");

await report.MeasureAsync(
    "8) Tampon yok: B'nin Debug kayıtlarından yazıldığı span'ı taşıyan",
    Expectation.Exactly(AdimSayisi),
    async () =>
    {
        var kosu = await tamponsuz.Value;
        return kosu.Say(k => k.SiparisNo == B && k.OlayAdi == Adim && k.Span == kosu.BAltSpani);
    },
    note: "Kayıtlar yazıldıkları anda, 'Stok ayrılıyor' alt etkinliğinin içinde sağlayıcıya ulaştı.");

await report.MeasureAsync(
    "9) İstek tamponu: B'nin Debug kayıtlarından yazıldığı span'ı taşıyan",
    Expectation.Exactly(0),
    async () =>
    {
        var kosu = await istekBasina.Value;
        return kosu.Say(k => k.SiparisNo == B && k.OlayAdi == Adim && k.Span == kosu.BAltSpani);
    },
    note: "Kayıtlar alt etkinliğin içinde yazıldı, ama sağlayıcıya ulaşmadılar; tampona girdiler.");

await report.MeasureAsync(
    "10) İstek tamponu: B'nin Debug kayıtlarından döküm anının span'ını taşıyan",
    Expectation.Exactly(AdimSayisi),
    async () =>
    {
        var kosu = await istekBasina.Value;
        return kosu.Say(k => k.SiparisNo == B && k.OlayAdi == Adim && k.Span == kosu.BIstekSpani);
    },
    note: "Döküm alt etkinlik kapandıktan sonra, isteğin kendi etkinliğinde yapıldı; kayıtlar onun span'ını taşıdı. İz " +
          "doğru, span yanlış.");

await report.MeasureAsync(
    "11) Tampon yok: B'nin Debug kayıtlarından Error'dan önce zamanlanan",
    Expectation.Exactly(AdimSayisi),
    async () =>
    {
        var kosu = await tamponsuz.Value;
        return kosu.Say(k => k.SiparisNo == B && k.OlayAdi == Adim && k.Zaman < kosu.BHataZamani);
    });

await report.MeasureAsync(
    "12) İstek tamponu: B'nin Debug kayıtlarından Error'dan önce zamanlanan",
    Expectation.Exactly(0),
    async () =>
    {
        var kosu = await istekBasina.Value;
        return kosu.Say(k => k.SiparisNo == B && k.OlayAdi == Adim && k.Zaman < kosu.BHataZamani);
    },
    note: "Tampon özgün zamanı saklıyor, ama OpenTelemetry IBufferedLogger değil. Dökülen kayıt sıradan bir Log çağrısıyla " +
          "geldi; OpenTelemetry zamanı o anki saatten aldı ve Error'dan sonraya düştü.");

return report.Print();

async Task<Kosu> KosAsync(Kurulum kurulum, bool eszamanli)
{
    var aktarici = new BellekAktarici("Lab_41.");
    var koreografi = new Koreografi();

    await using var uygulama = await LabsWebHost.StartAsync(
        app => app.MapPost("/siparis/{no:int}", async (int no, bool hatali, bool bekle, ILoggerFactory fabrika, IServiceProvider servisler, HttpResponse yanit) =>
        {
            yanit.Headers["X-Iz"] = Activity.Current?.TraceId.ToHexString() ?? "yok";
            yanit.Headers["X-Istek-Span"] = Activity.Current?.SpanId.ToHexString() ?? "yok";
            var logger = fabrika.CreateLogger(Kayitlar.SiparisKategorisi);

            if (hatali && bekle)
                await koreografi.AYazdi.Task.WaitAsync(Koreografi.Sure);

            using (var alt = kaynak.StartActivity("Stok ayrılıyor"))
            {
                yanit.Headers["X-Alt-Span"] = alt?.SpanId.ToHexString() ?? "yok";
                for (var adim = 1; adim <= AdimSayisi; adim++)
                    logger.AdimIslendi(no, adim);
            }

            if (!hatali)
            {
                koreografi.AYazdi.TrySetResult();
                if (bekle)
                    await koreografi.BDoktu.Task.WaitAsync(Koreografi.Sure);

                logger.SiparisTamamlandi(no);
                return Results.Ok();
            }

            await Task.Delay(hataOncesiBekleme);
            logger.SiparisIslenemedi(no);

            var tampon = (LogBuffer?)servisler.GetService<PerRequestLogBuffer>() ?? servisler.GetService<GlobalLogBuffer>();
            tampon?.Flush();

            koreografi.BDoktu.TrySetResult();
            return Results.StatusCode(StatusCodes.Status500InternalServerError);
        }),
        builder =>
        {
            builder.Logging.SetMinimumLevel(LogLevel.Debug);
            builder.Logging.AddFilter("Microsoft", LogLevel.Warning);
            builder.Logging.AddOpenTelemetry(o => o.AddProcessor(new SimpleLogRecordExportProcessor(aktarici)));
            builder.Services.AddOpenTelemetry().WithTracing(t => t.AddSource("Microsoft.AspNetCore", kaynak.Name));
            builder.Services.AddSingleton(koreografi);
            builder.Services.AddHostedService<MutabakatIscisi>();

            switch (kurulum)
            {
                case Kurulum.Global:
                    builder.Logging.AddGlobalBuffer(LogLevel.Debug);
                    break;
                case Kurulum.IstekBasina:
                    builder.Logging.AddPerIncomingRequestBuffer(LogLevel.Debug);
                    break;
            }
        });

    koreografi.IsciBasla.TrySetResult();
    await koreografi.IsciYazdi.Task.WaitAsync(Koreografi.Sure);

    var aIzi = ActivityTraceId.CreateRandom();
    var bIzi = ActivityTraceId.CreateRandom();

    var aIstegi = GonderAsync(uygulama, A, hatali: false, eszamanli, aIzi);
    var bIstegi = eszamanli
        ? GonderAsync(uygulama, B, hatali: true, eszamanli, bIzi)
        : Task.FromResult<Spanlar?>(null);

    await Task.WhenAll(aIstegi, bIstegi);

    var kayitlar = aktarici.Kayitlar;
    var bSpanlari = await bIstegi;
    var bHatasi = kayitlar.SingleOrDefault(k => k.OlayAdi == nameof(Kayitlar.SiparisIslenemedi));

    if (eszamanli && bHatasi is null)
        throw new InvalidOperationException("B'nin Error kaydı dışa aktarıcıya ulaşmadı; senaryo kurulmadı.");

    return new Kosu(
        kayitlar, aIzi, bIzi, bSpanlari?.Alt ?? default, bSpanlari?.Istek ?? default, bHatasi?.Zaman ?? DateTime.MaxValue);
}

async Task<Spanlar?> GonderAsync(LabApp uygulama, int no, bool hatali, bool bekle, ActivityTraceId iz)
{
    using var istek = new HttpRequestMessage(HttpMethod.Post, $"/siparis/{no}?hatali={hatali}&bekle={bekle}");
    istek.Headers.Add("traceparent", $"00-{iz.ToHexString()}-b7ad6b7169203331-01");

    using var yanit = await uygulama.Client.SendAsync(istek);
    var beklenenDurum = hatali ? HttpStatusCode.InternalServerError : HttpStatusCode.OK;
    var gorulenIz = yanit.Headers.TryGetValues("X-Iz", out var izler) ? izler.Single() : "yok";
    var altSpan = yanit.Headers.TryGetValues("X-Alt-Span", out var altlar) ? altlar.Single() : "yok";
    var istekSpani = yanit.Headers.TryGetValues("X-Istek-Span", out var istekler) ? istekler.Single() : "yok";

    if (yanit.StatusCode != beklenenDurum || gorulenIz != iz.ToHexString() || altSpan == "yok" || istekSpani == "yok"
        || altSpan == istekSpani)
        throw new InvalidOperationException(
            $"{no} numaralı istek {(int)yanit.StatusCode} döndü, iz {gorulenIz}, alt span {altSpan}, istek span'ı " +
            $"{istekSpani}; senaryo kurulmadı.");

    return new Spanlar(ActivitySpanId.CreateFromString(altSpan), ActivitySpanId.CreateFromString(istekSpani));
}

enum Kurulum { Tamponsuz, Global, IstekBasina }

sealed record Spanlar(ActivitySpanId Alt, ActivitySpanId Istek);

sealed record Kosu(
    IReadOnlyList<AktarilanKayit> Kayitlar, ActivityTraceId AIzi, ActivityTraceId BIzi,
    ActivitySpanId BAltSpani, ActivitySpanId BIstekSpani, DateTime BHataZamani)
{
    public int Say(Func<AktarilanKayit, bool> kosul) => Kayitlar.Count(kosul);
}
