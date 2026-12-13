using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using FurkanTural_Labs_Application.Diagnostics;
using FurkanTural_Labs_Host;
using Lab_44_ListPayload;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

const int YaziSayisi = 100;
const int SayfaBoyu = 12;
const int KartBasinaEnFazla = 1_000;
const string HtmlyeDuyarli = "<>&'+`\"";

var yazilar = Enumerable.Range(1, YaziSayisi)
    .Select(YaziDto.Olustur)
    .OrderByDescending(y => y.Id)
    .Take(SayfaBoyu)
    .ToList();
var kartlar = yazilar.Select(y => y.ToListeKarti()).ToList();

var karakter = yazilar.Sum(y => y.Icerik.Length);
var asciiDisi = yazilar.Sum(y => y.Icerik.Count(c => c > '\x7F'));
var htmlyeDuyarli = yazilar.Sum(y => y.Icerik.Count(c => HtmlyeDuyarli.Contains(c)));
var ekPay = SayfaBoyu * KartBasinaEnFazla;

var turkceIkiBayt = karakter + asciiDisi;
var htmlAltiBayt = turkceIkiBayt + 5 * htmlyeDuyarli;
var turkceAltiBayt = karakter + 5 * asciiDisi + 5 * htmlyeDuyarli;

var gevsek = Expectation.Between(turkceIkiBayt, turkceIkiBayt + ekPay);
var yalnizHtmlKacisli = Expectation.Between(htmlAltiBayt, htmlAltiBayt + ekPay);
var hepsiKacisli = Expectation.Between(turkceAltiBayt, turkceAltiBayt + ekPay);

await using var varsayilan = await BaslatAsync(null);
await using var unicode = await BaslatAsync(JavaScriptEncoder.Create(UnicodeRanges.All));
await using var mvc = await LabsWebHost.StartAsync(
    app => app.MapControllers(),
    builder =>
    {
        builder.Services.AddSingleton(new ListeVerisi(yazilar));
        builder.Services.AddControllers();
    });

var report = new LabReport(
    title: "Lab_44 — Liste yanıtı: 12 kartlık sayfa için API kaç bayt JSON yazıyor",
    claim: $"Bir API ucu en yeni {SayfaBoyu} yazıyı JSON olarak döndürüyor. Yazıların içeriği toplam " +
           $"{karakter:N0} karakter; bunların {asciiDisi:N0}'{TurkishSuffix.Possessive(asciiDisi)} ASCII dışında " +
           $"(ı, ş, ğ, ü, ö, ç), {htmlyeDuyarli:N0}'{TurkishSuffix.Possessive(htmlyeDuyarli)} " +
           "HTML'ye duyarlı (<, >, &, ', +, `). Değişen şey iki eksen: yanıtta içeriğin kendisi mi yoksa yalnızca " +
           "kart mı (başlık, slug, tarih, 160 karakterlik özet, okuma süresi) olduğu ve JSON'u hangi yolun, hangi " +
           "kodlayıcıyla yazdığı. Ölçülen şey sıkıştırılmamış yanıt gövdesinin bayt sayısı; her yanıtın kaynağa " +
           "birebir açıldığı da denetleniyor.",
    metric: "Yanıt bayt");

await report.MeasureAsync(
    "1) Minimal API, nesne döndür (varsayılan)",
    gevsek,
    () => OlcAsync(varsayilan, "/yazilar", yazilar),
    note: "Kodlayıcı ayarlanmadığında minimal API'nin JsonOptions'ı UnsafeRelaxedJsonEscaping kullanır: Türkçe " +
          "harfler UTF-8'de 2 bayt, HTML'ye duyarlı karakterler kaçışsız.");

await report.MeasureAsync(
    "2) Minimal API, UnicodeRanges.All",
    yalnizHtmlKacisli,
    () => OlcAsync(unicode, "/yazilar", yazilar),
    note: "Türkçe harfler yine 2 bayt; ama bu kodlayıcı HTML'ye duyarlı karakterleri \\uXXXX olarak 6 bayta " +
          "çıkarıyor. Ayar yanıtı büyüttü.");

await report.MeasureAsync(
    "3) Elle JsonSerializer.Serialize + Results.Text",
    hepsiKacisli,
    () => OlcAsync(varsayilan, "/yazilar-elle", yazilar),
    note: "JsonSerializerOptions.Web kodlayıcı belirtmez, JavaScriptEncoder.Default çalışır: ASCII dışındaki her " +
          "karakter ve HTML'ye duyarlı karakterler 6 bayt.");

await report.MeasureAsync(
    "4) Results.Json(yazilar, JsonSerializerOptions.Web)",
    hepsiKacisli,
    () => OlcAsync(varsayilan, "/yazilar-secenekli", yazilar),
    note: "Yanıtı çerçeve yazdı ama uçtan gelen seçeneklerle; kodlayıcısı olmayan seçenekler JavaScriptEncoder.Default " +
          "ile çalıştı. Sonuç 3 ile aynı.");

await report.MeasureAsync(
    "5) MVC, Ok(yazilar)",
    gevsek,
    () => OlcAsync(mvc, "/mvc/ok", yazilar),
    note: "ObjectResult'ı SystemTextJsonOutputFormatter yazdı; kodlayıcı ayarlanmadığı için UnsafeRelaxedJsonEscaping'e " +
          "düştü. Sonuç 1 ile aynı.");

await report.MeasureAsync(
    "6) MVC, Json(yazilar) — JsonResult",
    hepsiKacisli,
    () => OlcAsync(mvc, "/mvc/json", yazilar),
    note: "JsonResult'ı SystemTextJsonResultExecutor yazdı; MVC JsonOptions'ı olduğu gibi kullanır, kodlayıcısı " +
          "olmadığı için JavaScriptEncoder.Default çalıştı. Aynı uygulamada Ok ile Json farklı bayt yazdı.");

await report.MeasureAsync(
    "7) Liste kartı, minimal API varsayılanı",
    Expectation.AtMost(ekPay),
    () => OlcAsync(varsayilan, "/kartlar", kartlar),
    note: "Özet ve okuma süresi sunucuda hesaplandı; içerik yanıta girmedi.");

return report.Print();

async Task<LabApp> BaslatAsync(JavaScriptEncoder? kodlayici)
    => await LabsWebHost.StartAsync(
        app =>
        {
            app.MapGet("/yazilar", () => yazilar);
            app.MapGet("/yazilar-elle", () => Results.Text(
                JsonSerializer.Serialize(yazilar, JsonSerializerOptions.Web), "application/json"));
            app.MapGet("/yazilar-secenekli", () => Results.Json(yazilar, JsonSerializerOptions.Web));
            app.MapGet("/kartlar", () => kartlar);
        },
        builder =>
        {
            if (kodlayici is not null)
                builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Encoder = kodlayici);
        });

static async Task<int> OlcAsync<T>(LabApp app, string yol, List<T> kaynak)
{
    using var yanit = await app.Client.GetAsync(yol);
    yanit.EnsureSuccessStatusCode();

    var govde = await yanit.Content.ReadAsByteArrayAsync();
    var cozulen = JsonSerializer.Deserialize<List<T>>(govde, JsonSerializerOptions.Web);
    if (cozulen is null || !cozulen.SequenceEqual(kaynak))
        throw new InvalidOperationException($"{yol} yanıtı kaynağa birebir açılmadı.");

    return govde.Length;
}
