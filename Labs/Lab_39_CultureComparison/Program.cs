using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using FurkanTural_Labs_Application.Diagnostics;
using FurkanTural_Labs_Host;
using Lab_39_CultureComparison;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

if (Roller.Girdiler.Length != Roller.Kanonik.Length ||
    Roller.Girdiler.Where((rol, i) => !Ascii.IsValid(rol) || rol.Contains('I') || !Ascii.EqualsIgnoreCase(rol, Roller.Kanonik[i])).Any())
    throw new InvalidOperationException("Rol listeleri ASCII ve sıra sıra aynı adlar değil; senaryo kurulmadı.");

var hepsi = Roller.Girdiler.Length;
var iTasimayanlar = Roller.Girdiler.Count(rol => !rol.Contains('i'));

await using var uygulama = await LabsWebHost.StartAsync(app =>
{
    app.UseRequestLocalization(secenekler =>
    {
        secenekler.SetDefaultCulture("en-US");
        secenekler.AddSupportedCultures("en-US", "tr-TR");
        secenekler.AddSupportedUICultures("en-US", "tr-TR");
    });

    app.MapGet("/yetki/{rol}", (string rol, HttpResponse yanit) =>
    {
        yanit.Headers["X-Kultur"] = CultureInfo.CurrentCulture.Name;
        return Roller.KanonikKume.Contains(rol.ToUpper())
            ? Results.Ok()
            : Results.StatusCode(StatusCodes.Status403Forbidden);
    });
});

var report = new LabReport(
    title: "Lab_39 — Kültüre duyarlı karşılaştırma: tr-TR'de on rolün kaçı tanınıyor",
    claim: "On rol adı (Admin, Editor, Author…) kodda büyük harfle duran karşılıklarıyla (ADMIN, EDITOR, AUTHOR…) " +
           "eşleştiriliyor; beşinde küçük 'i' var. Değişen şey karşılaştırmanın yolu ve o an geçerli kültür. Ölçülen " +
           "şey on rolden kaçının tanındığı.",
    metric: "Tanınan");

await report.MeasureAsync(
    "1) İstek, Accept-Language: en-US, ToUpper()",
    Expectation.Exactly(hepsi),
    () => IstekleOlcAsync("en-US"),
    note: "Geliştirici makinesindeki durum. ToUpper() İngilizce kurallarla çalıştı, on rolün onu da tanındı.");

await report.MeasureAsync(
    "2) İstek, Accept-Language: tr-TR, ToUpper()",
    Expectation.Exactly(iTasimayanlar),
    () => IstekleOlcAsync("tr-TR"),
    note: "Aynı uç, aynı veri; yalnızca başlık değişti. Ara katman kültürü tr-TR yaptı ve ToUpper() 'Admin'i " +
          "'ADMİN' yaptı. 'i' taşıyan beş rol 403 aldı.");

await report.MeasureAsync(
    "3) tr-TR, Equals + CurrentCultureIgnoreCase",
    Expectation.Exactly(iTasimayanlar),
    () => KulturdeOlc("tr-TR", () => rol => Roller.Kanonik.Any(k => string.Equals(rol, k, StringComparison.CurrentCultureIgnoreCase))),
    note: "Büyük/küçük harfi yok saymak kültürün kuralıyla yapıldı. Türkçede I'nın küçüğü ı, i'nin büyüğü İ; " +
          "i ile I aynı harfin iki hâli sayılmadı.");

await report.MeasureAsync(
    "4) tr-TR, Equals + OrdinalIgnoreCase",
    Expectation.Exactly(hepsi),
    () => KulturdeOlc("tr-TR", () => rol => Roller.Kanonik.Any(k => string.Equals(rol, k, StringComparison.OrdinalIgnoreCase))),
    note: "Sıralı karşılaştırma kültüre bakmıyor. Kültür hâlâ tr-TR, on rolün onu da tanındı.");

await report.MeasureAsync(
    "5) Sözlük tr-TR'de kuruldu, arama en-US'te",
    Expectation.Exactly(iTasimayanlar),
    () =>
    {
        using var kultur = new KulturKapsami("tr-TR");
        var sozluk = Roller.Kanonik.ToDictionary(k => k, _ => true, StringComparer.CurrentCultureIgnoreCase);

        kultur.Gec("en-US");
        if (!string.Equals("Admin", "ADMIN", StringComparison.CurrentCultureIgnoreCase))
            throw new InvalidOperationException("Arama anındaki kültür 'Admin' ile 'ADMIN'i eşit saymadı; senaryo kurulmadı.");

        return Task.FromResult(Roller.Say(sozluk.ContainsKey));
    },
    note: "Arama sırasında kültür en-US'ti ve en-US 'Admin' ile 'ADMIN'i eşit sayıyor. Karşılaştırıcı kültürü " +
          "sözlük kurulurken almıştı; tr-TR kurallarıyla aradı.");

await report.MeasureAsync(
    "6) tr-TR, Regex IgnoreCase",
    Expectation.Exactly(iTasimayanlar),
    () => KulturdeOlc("tr-TR", () => Desen(RegexOptions.IgnoreCase).IsMatch),
    note: "Desen kurulurken kültürü aldı. Türkçe eşlemede I yalnızca ı ile eşdeğer; 'Admin'deki i, ADMIN'deki " +
          "I'ya uymadı.");

await report.MeasureAsync(
    "7) tr-TR, Regex IgnoreCase + CultureInvariant",
    Expectation.Exactly(hepsi),
    () => KulturdeOlc("tr-TR", () => Desen(RegexOptions.IgnoreCase | RegexOptions.CultureInvariant).IsMatch),
    note: "CultureInvariant desene sabit kültürün eşlemesini verdi: I ile i eşdeğer.");

await report.MeasureAsync(
    "8) tr-TR'de ToUpper() ile saklandı ve arandı",
    Expectation.Exactly(hepsi),
    () => SakliOlc(rol => rol.ToUpper()),
    note: "Yazan ve arayan aynı kültürde aynı çağrıyı yaptı. Saklanan 'ADMİN' yanlış ama tutarlı; hata görünmüyor.");

await report.MeasureAsync(
    "9) tr-TR'de ToUpper() ile saklandı, ToUpperInvariant() ile arandı",
    Expectation.Exactly(iTasimayanlar),
    () => SakliOlc(rol => rol.ToUpperInvariant()),
    note: "Arama kodu düzeltildi, veri düzeltilmedi. 'ADMIN' arandı, saklanan 'ADMİN'di.");

return report.Print();

async Task<int> IstekleOlcAsync(string kultur)
{
    var sonuclar = new Dictionary<string, bool>(StringComparer.Ordinal);

    foreach (var rol in Roller.Girdiler)
    {
        using var istek = new HttpRequestMessage(HttpMethod.Get, $"/yetki/{rol}");
        istek.Headers.AcceptLanguage.ParseAdd(kultur);

        using var yanit = await uygulama.Client.SendAsync(istek);
        var gelenKultur = yanit.Headers.TryGetValues("X-Kultur", out var degerler) ? degerler.Single() : "yok";

        if (gelenKultur != kultur || yanit.StatusCode is not (HttpStatusCode.OK or HttpStatusCode.Forbidden))
            throw new InvalidOperationException(
                $"{rol} isteği {gelenKultur} kültüründe {(int)yanit.StatusCode} döndü; {kultur} bekleniyordu, senaryo kurulmadı.");

        sonuclar[rol] = yanit.StatusCode == HttpStatusCode.OK;
    }

    return Roller.Say(rol => sonuclar[rol]);
}

static Task<int> KulturdeOlc(string kultur, Func<Func<string, bool>> kur)
{
    using var _ = new KulturKapsami(kultur);
    var taniniyor = kur();
    return Task.FromResult(Roller.Say(taniniyor));
}

static Regex Desen(RegexOptions secenekler) =>
    new($"^(?:{string.Join('|', Roller.Kanonik)})$", secenekler);

static Task<int> SakliOlc(Func<string, string> arananAnahtar)
{
    using var _ = new KulturKapsami("tr-TR");
    var saklanan = Roller.Girdiler.Select(rol => rol.ToUpper()).ToHashSet(StringComparer.Ordinal);

    if (saklanan.Count != Roller.Girdiler.Length)
        throw new InvalidOperationException($"{saklanan.Count} ad saklandı, {Roller.Girdiler.Length} bekleniyordu; senaryo kurulmadı.");

    return Task.FromResult(Roller.Say(rol => saklanan.Contains(arananAnahtar(rol))));
}
