using FurkanTural_Labs_Application.Diagnostics;
using Lab_50_OptionsValidation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

const int N = Duzenek.IstekSayisi;
const string DogruAdres = "https://api.ornek.test";

var report = new LabReport(
    title: "Lab_50 — Seçenek doğrulaması: ayardaki hata, uygulama başladıktan sonra 10 isteğin kaçına ulaştı",
    claim: "Her senaryoda aynı süreçte bir minimal host, ayarlarında tek bir hatayla başlatılıyor: ya bir anahtar adı " +
           "yanlış yazılmış, ya değer boş, ya da iç içe bir değer aralık dışında. Uygulama başlarsa 10 istek gönderiliyor. " +
           "Ölçülen şey, hatanın ulaştığı istek: yanıtı 500 olan ya da doğru ayarın vereceği değeri döndürmeyen.",
    metric: "İstek");

await report.MeasureAsync(
    "1) Configure<T> — anahtar adı yanlış yazılmış",
    Expectation.Exactly(N),
    () => Duzenek.OlcAsync(new Senaryo(
        Ayar(("Api:TabanAdres", null), ("Api:TabanAdress", DogruAdres)),
        b => b.Services.Configure<ApiAyarlari>(b.Configuration.GetSection("Api")),
        sp => sp.GetRequiredService<IOptions<ApiAyarlari>>().Value.TabanAdres,
        DogruAdres,
        GorulenDeger: "")),
    note: "Uygulama başladı; TabanAdres varsayılan boş dizesiyle kaldı ve her istek onu okudu.");

await report.MeasureAsync(
    "2) Configuration[...] ?? throw — değer boş dize",
    Expectation.Exactly(N),
    () => Duzenek.OlcAsync(new Senaryo(
        Ayar(("Api:TabanAdres", "")),
        b =>
        {
            var adres = b.Configuration["Api:TabanAdres"]
                ?? throw new InvalidOperationException("Api:TabanAdres yapılandırılmamış.");
            b.Services.AddSingleton(new SabitAdres(adres));
        },
        sp => sp.GetRequiredService<SabitAdres>().Deger,
        DogruAdres,
        GorulenDeger: "")),
    note: "?? yalnızca null'ı yakalıyor; boş dize kontrolden geçti.");

await report.MeasureAsync(
    "3) Configuration[...] ?? varsayılan — anahtar adı yanlış yazılmış",
    Expectation.Exactly(N),
    () => Duzenek.OlcAsync(new Senaryo(
        Ayar(("Api:TabanAdres", null), ("Api:TabanAdress", DogruAdres)),
        b => b.Services.AddSingleton(new SabitAdres(b.Configuration["Api:TabanAdres"] ?? "https://localhost:7000")),
        sp => sp.GetRequiredService<SabitAdres>().Deger,
        DogruAdres,
        GorulenDeger: "https://localhost:7000")),
    note: "Anahtar bulunamayınca geliştirme adresi devreye girdi; hiçbir yerde hata görünmedi.");

await report.MeasureAsync(
    "4) ValidateDataAnnotations — ValidateOnStart yok",
    Expectation.Exactly(N),
    () => Duzenek.OlcAsync(new Senaryo(
        Ayar(("Api:TabanAdres", null), ("Api:TabanAdress", DogruAdres)),
        b => b.Services.AddOptions<ApiAyarlari>().BindConfiguration("Api").ValidateDataAnnotations(),
        sp => sp.GetRequiredService<IOptions<ApiAyarlari>>().Value.TabanAdres,
        DogruAdres,
        SunucuHatasi: true)),
    note: "Uygulama başladı; doğrulama değerin ilk okunduğu istekte çalıştı ve 10 isteğin her biri 500 aldı.");

await report.MeasureAsync(
    "5) ValidateDataAnnotations + ValidateOnStart",
    Expectation.Exactly(0),
    () => Duzenek.OlcAsync(new Senaryo(
        Ayar(("Api:TabanAdres", null), ("Api:TabanAdress", DogruAdres)),
        b => b.Services.AddOptions<ApiAyarlari>().BindConfiguration("Api").ValidateDataAnnotations().ValidateOnStart(),
        sp => sp.GetRequiredService<IOptions<ApiAyarlari>>().Value.TabanAdres,
        DogruAdres,
        typeof(OptionsValidationException))),
    note: "StartAsync OptionsValidationException ile durdu; hiçbir istek karşılanmadı.");

await report.MeasureAsync(
    "6) ValidateOnStart — iç içe değer aralık dışında",
    Expectation.Exactly(N),
    () => Duzenek.OlcAsync(new Senaryo(
        Ayar(("Api:YenidenDeneme:Adet", "99")),
        b => b.Services.AddOptions<ApiAyarlari>().BindConfiguration("Api").ValidateDataAnnotations().ValidateOnStart(),
        sp => sp.GetRequiredService<IOptions<ApiAyarlari>>().Value.YenidenDeneme.Adet.ToString(),
        "3",
        GorulenDeger: "99")),
    note: "[Range(0, 5)] iç içe nesnede; DataAnnotations yalnızca üst sınıfın özelliklerine baktı ve 99 geçti.");

await report.MeasureAsync(
    "7) ValidateOnStart + [ValidateObjectMembers]",
    Expectation.Exactly(0),
    () => Duzenek.OlcAsync(new Senaryo(
        Ayar(("Api:YenidenDeneme:Adet", "99")),
        b => b.Services.AddOptions<DerinApiAyarlari>().BindConfiguration("Api").ValidateDataAnnotations().ValidateOnStart(),
        sp => sp.GetRequiredService<IOptions<DerinApiAyarlari>>().Value.YenidenDeneme.Adet.ToString(),
        "3",
        typeof(OptionsValidationException))),
    note: "Öznitelik doğrulamayı iç içe nesneye taşıdı; StartAsync OptionsValidationException ile durdu.");

await report.MeasureAsync(
    "8) [OptionsValidator] kaynak üreteci + ValidateOnStart",
    Expectation.Exactly(0),
    () => Duzenek.OlcAsync(new Senaryo(
        Ayar(("Api:YenidenDeneme:Adet", "99")),
        b =>
        {
            b.Services.AddOptions<DerinApiAyarlari>().BindConfiguration("Api").ValidateOnStart();
            b.Services.AddSingleton<IValidateOptions<DerinApiAyarlari>, DerinApiAyarlariDogrulayici>();
        },
        sp => sp.GetRequiredService<IOptions<DerinApiAyarlari>>().Value.YenidenDeneme.Adet.ToString(),
        "3",
        typeof(OptionsValidationException))),
    note: "ValidateDataAnnotations çağrılmadı; derleme anında üretilen doğrulayıcı iç içe hatayı yakaladı.");

await report.MeasureAsync(
    "9) ValidateOnStart — aralık içi bir alanın anahtar adı yanlış",
    Expectation.Exactly(N),
    () => Duzenek.OlcAsync(new Senaryo(
        Ayar(("Api:ZamanAsimiSaniye", null), ("Api:ZamanAsimiSaniyesi", "30")),
        b => b.Services.AddOptions<ApiAyarlari>().BindConfiguration("Api").ValidateDataAnnotations().ValidateOnStart(),
        sp => sp.GetRequiredService<IOptions<ApiAyarlari>>().Value.ZamanAsimiSaniye.ToString(),
        "30",
        GorulenDeger: "10")),
    note: "Yazılan 30 hiç bağlanmadı; varsayılan 10 [Range(1, 60)] içinde olduğu için doğrulama geçti.");

await report.MeasureAsync(
    "10) ValidateOnStart + ErrorOnUnknownConfiguration",
    Expectation.Exactly(0),
    () => Duzenek.OlcAsync(new Senaryo(
        Ayar(("Api:ZamanAsimiSaniye", null), ("Api:ZamanAsimiSaniyesi", "30")),
        b => b.Services.AddOptions<ApiAyarlari>()
            .BindConfiguration("Api", o => o.ErrorOnUnknownConfiguration = true)
            .ValidateDataAnnotations()
            .ValidateOnStart(),
        sp => sp.GetRequiredService<IOptions<ApiAyarlari>>().Value.ZamanAsimiSaniye.ToString(),
        "30",
        typeof(InvalidOperationException))),
    note: "Bağlayıcı karşılığı olmayan anahtarı reddetti; StartAsync InvalidOperationException ile durdu.");

return report.Print();

static IReadOnlyDictionary<string, string?> Ayar(params (string Anahtar, string? Deger)[] degisiklikler)
{
    var ayarlar = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
    {
        ["Api:TabanAdres"] = DogruAdres,
        ["Api:ZamanAsimiSaniye"] = "30",
        ["Api:YenidenDeneme:Adet"] = "3",
    };

    foreach (var (anahtar, deger) in degisiklikler)
    {
        if (deger is null)
            ayarlar.Remove(anahtar);
        else
            ayarlar[anahtar] = deger;
    }

    return ayarlar;
}
