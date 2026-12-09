using System.Diagnostics;
using FurkanTural_Labs_Application.Diagnostics;
using Lab_41_BatchTracing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Trace;

const int Parti = TopluYayinci.PartiBoyutu;
var istekKaynagi = new ActivitySource("Lab_41.Istek");

var baglamYok = new Lazy<Task<Kosu>>(() => KosAsync(YayinModu.BaglamYok));
var ilkEbeveyn = new Lazy<Task<Kosu>>(() => KosAsync(YayinModu.IlkEbeveyn));
var baglantilar = new Lazy<Task<Kosu>>(() => KosAsync(YayinModu.Baglantilar));
var ogeBasinaAlt = new Lazy<Task<Kosu>>(() => KosAsync(YayinModu.OgeBasinaAlt));
var satirdan = new Lazy<Task<Kosu>>(() => KosAsync(YayinModu.Satirdan));

var report = new LabReport(
    title: "Lab_41 — Toplu gönderim: tek gönderim kaç isteğin izine bağlı kalıyor",
    claim: $"{Parti} ayrı istek işini bir kuyruğa bırakıp dönüyor; worker servisindeki toplu yayıncı {Parti} işi tek " +
           "gönderimde yolluyor. İz bağlamı farklı yollarla taşınıyor. Ölçülen, iki yönden biri: gönderimin span'ından " +
           "kaç isteğin izine ulaşıldığı ya da isteğin iz kimliğiyle arayınca kaç istekte gönderimin span'ı veya " +
           "kaydının bulunduğu.",
    metric: "İstek izi");

await report.MeasureAsync(
    "1) Bağlam taşınmadı: istek izinden bulunan gönderim",
    Expectation.Exactly(0),
    async () => (await baglamYok.Value).IstektenBulunan(),
    note: "İşçide Activity yok; gönderim yeni bir izin kökü oldu. Hiçbir isteğin izinde gönderim görünmüyor.");

await report.MeasureAsync(
    "2) İlk işin bağlamı ebeveyn: istek izinden bulunan gönderim",
    Expectation.Exactly(1),
    async () => (await ilkEbeveyn.Value).IstektenBulunan(),
    note: $"Lab_40'taki düzeltme olduğu gibi uygulandı. Gönderim ilk isteğin izine girdi; kalan {Parti - 1} istek onu " +
          "hiç görmüyor.");

await report.MeasureAsync(
    $"3) {Parti} ActivityLink: gönderim span'ından ulaşılan istek izi",
    Expectation.Exactly(Parti),
    async () => (await baglantilar.Value).GonderimdenUlasilan(),
    note: "Gönderim kendi izinin kökü; her isteğin bağlamı ona bağlantı olarak eklendi.");

await report.MeasureAsync(
    $"4) {Parti} ActivityLink: istek izinden bulunan gönderim",
    Expectation.Exactly(0),
    async () => (await baglantilar.Value).IstektenBulunan(),
    note: "Bağlantı tek yönlü: gönderimin span'ında duruyor. İsteğin iz kimliğiyle aranınca ne gönderimin span'ı ne " +
          "de toplu gönderim kaydı çıkıyor.");

await report.MeasureAsync(
    $"5) Bağlantı + öğe başına alt etkinlik: istek izinden bulunan gönderim",
    Expectation.Exactly(Parti),
    async () => (await ogeBasinaAlt.Value).IstektenBulunan(),
    note: "Gönderimin içinde her iş için, ebeveyni o isteğin bağlamı olan kısa bir etkinlik açıldı ve işin kaydı onun " +
          "içinde yazıldı. Her isteğin izinde kendi işinin span'ı ve kaydı var; alt etkinlik de gönderime bağlantı taşıyor.");

await report.MeasureAsync(
    "6) Aynısı: gönderim span'ından ulaşılan istek izi",
    Expectation.Exactly(Parti),
    async () => (await ogeBasinaAlt.Value).GonderimdenUlasilan(),
    note: "Alt etkinlikler gönderimin bağlantılarını değiştirmedi; iki yön birlikte tuttu.");

await report.MeasureAsync(
    "7) Satıra yazılan traceparent'tan kurulan bağlantılar",
    Expectation.Exactly(Parti),
    async () => (await satirdan.Value).GonderimdenUlasilan(),
    note: "İş, ActivityContext yerine bir tablo satırının sütunu gibi yalnızca bir metin taşıdı: istekteki Activity.Id, " +
          "yani W3C traceparent. Yayıncı bağlamı ActivityContext.TryParse ile geri kurdu.");

return report.Print();

async Task<Kosu> KosAsync(YayinModu mod)
{
    var spanAktarici = new SpanAktarici();
    var kayitAktarici = new KayitAktarici(YayinKayitlari.Kategori);
    var kuyruk = new GonderimKuyrugu(mod);

    var builder = Host.CreateApplicationBuilder();
    builder.Logging.ClearProviders();
    builder.Logging.AddFilter("Microsoft", LogLevel.Warning);
    builder.Logging.AddOpenTelemetry(o => o.AddProcessor(new SimpleLogRecordExportProcessor(kayitAktarici)));
    builder.Services.AddOpenTelemetry().WithTracing(t => t
        .AddSource(istekKaynagi.Name, TopluYayinci.Kaynak.Name)
        .AddProcessor(new SimpleActivityExportProcessor(spanAktarici)));
    builder.Services.AddSingleton(kuyruk);
    builder.Services.AddHostedService<TopluYayinci>();

    using var host = builder.Build();
    await host.StartAsync();

    var istekIzleri = new List<ActivityTraceId>();
    for (var no = 1; no <= Parti; no++)
    {
        using var istek = istekKaynagi.StartActivity("POST /siparis", ActivityKind.Server)
            ?? throw new InvalidOperationException("İstek etkinliği başlamadı; senaryo kurulmadı.");

        if (!istek.Recorded || istek.Parent is not null)
            throw new InvalidOperationException("İstek etkinliği kök ve örneklenmiş olmalıydı; senaryo kurulmadı.");

        istekIzleri.Add(istek.TraceId);
        kuyruk.Isler.Writer.TryWrite(mod switch
        {
            YayinModu.BaglamYok => new GonderimIsi(no, default, null),
            YayinModu.Satirdan => new GonderimIsi(no, default, istek.Id),
            _ => new GonderimIsi(no, istek.Context, null),
        });
    }

    kuyruk.Isler.Writer.Complete();
    await kuyruk.Bitti.Task.WaitAsync(TimeSpan.FromSeconds(10));
    await host.StopAsync();

    var kosu = new Kosu(istekIzleri, spanAktarici.Spanlar, kayitAktarici.Kayitlar);
    if (kosu.Spanlar.Count(s => s.Ad == TopluYayinci.GonderimAdi) != 1)
        throw new InvalidOperationException("Tek bir gönderim span'ı bekleniyordu; senaryo kurulmadı.");

    return kosu;
}

sealed record Kosu(
    IReadOnlyList<ActivityTraceId> IstekIzleri, IReadOnlyList<AktarilanSpan> Spanlar, IReadOnlyList<AktarilanKayit> Kayitlar)
{
    private AktarilanSpan Gonderim => Spanlar.Single(s => s.Ad == TopluYayinci.GonderimAdi);

    public int GonderimdenUlasilan() =>
        IstekIzleri.Count(iz => Gonderim.Iz == iz || Gonderim.Baglantilar.Contains(iz));

    public int IstektenBulunan() =>
        IstekIzleri.Count(iz =>
            Spanlar.Any(s => s.Kaynak == TopluYayinci.Kaynak.Name && s.Iz == iz) || Kayitlar.Any(k => k.Iz == iz));
}
