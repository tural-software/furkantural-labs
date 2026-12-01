using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using FurkanTural_Labs_Application.Diagnostics;
using FurkanTural_Labs_Host;
using Lab_36_ModelValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

(string Ad, string Alan, Action<JsonObject> Boz)[] kusurlar =
[
    ("müşteri adı yok", "Musteri", j => j["musteri"] = null),
    ("e-posta biçimi bozuk", "Eposta", j => j["eposta"] = "ayse-ornek.com"),
    ("adreste şehir yok", "Adres.Sehir", j => j["adres"]!["sehir"] = null),
    ("ilk kalemin adedi 0", "Kalemler[0].Adet", j => j["kalemler"]![0]!["adet"] = 0),
    ("teslim tarihi sipariş tarihinden önce", "TeslimTarihi", j => j["teslimTarihi"] = "2026-11-28"),
];

await using var dogrulamasiz = await LabsWebHost.StartAsync(
    app =>
    {
        app.MapPost("/yok", (SiparisIstegi istek, IslemSayaci sayac) => Isle(sayac));
        app.MapPost("/elle-varsayilan", (SiparisIstegi istek, IslemSayaci sayac) => ElleDogrula(istek, tumOzellikler: false, sayac));
        app.MapPost("/elle-tum", (SiparisIstegi istek, IslemSayaci sayac) => ElleDogrula(istek, tumOzellikler: true, sayac));
        app.MapPost("/elle-tum-kayit", (SiparisKaydi istek, IslemSayaci sayac) => ElleDogrula(istek, tumOzellikler: true, sayac));
    },
    builder => builder.Services.AddSingleton<IslemSayaci>());

await using var yerlesik = await LabsWebHost.StartAsync(
    app =>
    {
        app.MapPost("/sinif", (SiparisIstegi istek, IslemSayaci sayac) => Isle(sayac));
        app.MapPost("/kayit", (SiparisKaydi istek, IslemSayaci sayac) => Isle(sayac));
    },
    builder =>
    {
        builder.Services.AddSingleton<IslemSayaci>();
        builder.Services.AddValidation();
    });

await using var mvc = await LabsWebHost.StartAsync(
    app => app.MapControllers(),
    builder =>
    {
        builder.Services.AddSingleton<IslemSayaci>();
        builder.Services.AddControllers();
    });

var report = new LabReport(
    title: "Lab_36 — Model doğrulama: kusurlu siparişlerin kaçı işleyiciye ulaşıp kabul ediliyor",
    claim: $"{kusurlar.Length} sipariş gönderiliyor, her birinde tek bir kusur var: " +
           string.Join(", ", kusurlar.Select(k => k.Ad)) + ". Her senaryoda önce kusursuz bir siparişin " +
           "kabul edildiği denetleniyor. Ölçülen şey, kusurlu siparişlerden kaçının 200 ile kabul edildiği.",
    metric: "Kabul edilen kusurlu");

await report.MeasureAsync(
    "1) Minimal API, doğrulama yok",
    Expectation.Exactly(kusurlar.Length),
    () => OlcAsync(dogrulamasiz, "/yok"),
    note: "Minimal API gövdeyi nesneye çeviriyor ve işleyiciyi çağırıyor. Öznitelikler sınıfta duruyor ama " +
          "onları okuyan bir adım boru hattında yok.");

await report.MeasureAsync(
    "2) Minimal API, elle Validator.TryValidateObject, varsayılan aşırı yükleme",
    Expectation.Exactly(3),
    () => OlcAsync(dogrulamasiz, "/elle-varsayilan"),
    note: "Üç parametreli aşırı yükleme validateAllProperties: false geçiyor: kök nesnenin özelliklerinde " +
          "yalnızca [Required] denetleniyor. Eksik müşteri ve IValidatableObject'in yakaladığı tarih " +
          "reddedildi; bozuk e-posta bu yüzden geçti, şehirsiz adres ve 0 adetli kalem iç içe oldukları için.");

await report.MeasureAsync(
    "3) Minimal API, elle Validator.TryValidateObject, validateAllProperties: true",
    Expectation.Exactly(2),
    () => OlcAsync(dogrulamasiz, "/elle-tum"),
    note: "Bozuk e-posta da yakalandı. Validator yalnızca kökteki nesnenin özniteliklerine bakıyor: Adres " +
          "boş olmadığı için [Required] geçti, Adres'in içine ve listenin elemanlarına inilmedi.");

await report.MeasureAsync(
    "4) Aynı çağrı, DTO konumsal record",
    Expectation.Exactly(4),
    () => OlcAsync(dogrulamasiz, "/elle-tum-kayit"),
    note: "Konumsal parametreye yazılan öznitelik parametrede kalıyor, üretilen özelliğe geçmiyor. Validator " +
          "özelliklere baktığı için hiçbir öznitelik görmedi; yalnızca IValidatableObject çalıştı.");

await report.MeasureAsync(
    "5) Minimal API, .NET 10 AddValidation",
    Expectation.Exactly(0),
    () => OlcAsync(yerlesik, "/sinif"),
    note: "Kaynak üreteci hangi türlerin ve üyelerin doğrulanacağını uçların parametre türlerinden derleme " +
          "anında çıkarıyor; uç filtresi iç içe nesnelere ve liste elemanlarına iniyor. Beşi de 400 aldı.");

await report.MeasureAsync(
    "6) AddValidation, DTO konumsal record",
    Expectation.Exactly(0),
    () => OlcAsync(yerlesik, "/kayit"),
    note: "Üretilen kod öznitelikleri çalışma anında hem özellikten hem de aynı adlı kurucu parametresinden " +
          "okuyor. 4'teki sorun record'da değil, Validator'da.");

await report.MeasureAsync(
    "7) MVC denetleyici, [ApiController] yok",
    Expectation.Exactly(kusurlar.Length),
    () => OlcAsync(mvc, "/mvc/korumasiz", beklenenGecersizModel: kusurlar.Length),
    note: "Doğrulama çalıştı ve beş isteğin beşinde de ModelState.IsValid false'tu. Eylemi durduran bir şey " +
          "olmadığı için beşi de işlendi.");

await report.MeasureAsync(
    "8) MVC denetleyici, [ApiController]",
    Expectation.Exactly(0),
    () => OlcAsync(mvc, "/mvc/korumali"),
    note: "[ApiController] ModelStateInvalidFilter'ı ekliyor: geçersiz ModelState eylem çalışmadan 400 ile " +
          "dönüyor.");

return report.Print();

async Task<int> OlcAsync(LabApp uygulama, string yol, int? beklenenGecersizModel = null)
{
    var sayac = uygulama.Services.GetRequiredService<IslemSayaci>();
    sayac.Sifirla();

    using (var gecerli = await GonderAsync(uygulama, yol, GecerliSiparis()))
    {
        if (gecerli.StatusCode != HttpStatusCode.OK)
            throw new InvalidOperationException(
                $"{yol}: kusursuz sipariş {(int)gecerli.StatusCode} aldı, 200 bekleniyordu; senaryo kurulmadı.");
    }

    var kabul = 0;
    foreach (var kusur in kusurlar)
    {
        var govde = GecerliSiparis();
        kusur.Boz(govde);

        using var yanit = await GonderAsync(uygulama, yol, govde);
        if (yanit.StatusCode == HttpStatusCode.OK)
        {
            kabul++;
            continue;
        }

        if (yanit.StatusCode != HttpStatusCode.BadRequest)
            throw new InvalidOperationException(
                $"{yol}: '{kusur.Ad}' {(int)yanit.StatusCode} aldı, 200 ya da 400 bekleniyordu; senaryo kurulmadı.");

        var alanlar = await HataAlanlariAsync(yanit);
        if (alanlar.Count != 1 || !string.Equals(alanlar[0], kusur.Alan, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                $"{yol}: '{kusur.Ad}' 400 aldı ama hata yalnızca {kusur.Alan} alanında değil " +
                $"({string.Join(", ", alanlar)}); senaryo kurulmadı.");
    }

    if (sayac.Islenen != kabul + 1)
        throw new InvalidOperationException(
            $"{yol}: {kabul + 1} istek kabul edildi ama işleyici {sayac.Islenen} kez çalıştı; senaryo kurulmadı.");

    if (beklenenGecersizModel is { } beklenen && sayac.GecersizModel != beklenen)
        throw new InvalidOperationException(
            $"{yol}: eylem {sayac.GecersizModel} istekte geçersiz ModelState gördü, {beklenen} bekleniyordu; senaryo kurulmadı.");

    return kabul;
}

static JsonObject GecerliSiparis() => new()
{
    ["musteri"] = "Ayşe Yılmaz",
    ["eposta"] = "ayse@ornek.com",
    ["adres"] = new JsonObject { ["sehir"] = "Erzurum" },
    ["kalemler"] = new JsonArray(new JsonObject { ["urun"] = "Defter", ["adet"] = 2 }),
    ["siparisTarihi"] = "2026-12-01",
    ["teslimTarihi"] = "2026-12-05",
};

static Task<HttpResponseMessage> GonderAsync(LabApp uygulama, string yol, JsonObject govde) =>
    uygulama.Client.PostAsync(yol, new StringContent(govde.ToJsonString(), Encoding.UTF8, "application/json"));

static async Task<List<string>> HataAlanlariAsync(HttpResponseMessage yanit)
{
    using var belge = JsonDocument.Parse(await yanit.Content.ReadAsStringAsync());
    return belge.RootElement.TryGetProperty("errors", out var hatalar)
        ? [.. hatalar.EnumerateObject().Select(p => p.Name)]
        : [];
}

static IResult Isle(IslemSayaci sayac)
{
    sayac.Isle();
    return Results.Ok();
}

static IResult ElleDogrula(object istek, bool tumOzellikler, IslemSayaci sayac)
{
    var sonuclar = new List<ValidationResult>();
    var baglam = new ValidationContext(istek);
    var gecerli = tumOzellikler
        ? Validator.TryValidateObject(istek, baglam, sonuclar, validateAllProperties: true)
        : Validator.TryValidateObject(istek, baglam, sonuclar);

    if (!gecerli)
        return Results.ValidationProblem(sonuclar
            .SelectMany(s => s.MemberNames.DefaultIfEmpty(string.Empty), (s, alan) => (Alan: alan, Mesaj: s.ErrorMessage ?? string.Empty))
            .GroupBy(h => h.Alan)
            .ToDictionary(g => g.Key, g => g.Select(h => h.Mesaj).ToArray()));

    return Isle(sayac);
}
