using FurkanTural_Labs_Application.Diagnostics;
using Lab_56_ForwardedSpoofing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;

Environment.SetEnvironmentVariable(Duzenek.OrtamDegiskeni, null);

const int N = Duzenek.IstekSayisi;
const int Sinir = Duzenek.Sinir;

var report = new LabReport(
    title: "Lab_56 — X-Forwarded-For: IP başına 5 istek sınırında tek saldırganın 20 isteğinin kaçı geçti",
    claim: "Her senaryoda aynı süreçte bir Kestrel kuruluyor. Hız sınırlayıcı istekleri RemoteIpAddress'e göre bölüyor ve her " +
           "adrese saatte 5 istek veriyor. İki dinleyici iki ağ yolunu temsil ediyor: vekilin yolunda bağlantının uzak adresi " +
           "10.0.0.5, uygulamanın açık kalmış portunda saldırganın adresi 198.51.100.7. Saldırgan 20 istek gönderiyor ve her " +
           "birine farklı bir uydurma X-Forwarded-For (203.0.113.1–20) yazıyor; vekil kendi gördüğü adresi başlığın sonuna " +
           "ekliyor. Ölçülen şey, sınırlayıcıdan geçip 200 alan istek. Geçen her istekte uygulamanın gördüğü adres de " +
           "denetleniyor: ya saldırganın gerçek adresi ya da o isteğin uydurma adresi.",
    metric: "Geçen istek");

await report.MeasureAsync(
    "1) KnownProxies = 10.0.0.5 — saldırgan vekilden",
    Expectation.Exactly(Sinir),
    () => Duzenek.OlcAsync(new Senaryo(Yol.Vekil, app => app.UseForwardedHeaders(Secenek(vekil: true)), Gorulen.GercekAdres)),
    note: "Vekilin eklediği en sağdaki giriş alındı; 20 isteğin hepsi saldırganın gerçek adresine düştü.");

await report.MeasureAsync(
    "2) KnownProxies = 10.0.0.5 — saldırgan doğrudan porta",
    Expectation.Exactly(Sinir),
    () => Duzenek.OlcAsync(new Senaryo(Yol.Dogrudan, app => app.UseForwardedHeaders(Secenek(vekil: true)), Gorulen.GercekAdres)),
    note: "Bağlantı güvenilir bir vekilden gelmediği için başlık hiç okunmadı.");

await report.MeasureAsync(
    "3) Herkese güven, ForwardLimit 1 — saldırgan vekilden",
    Expectation.Exactly(Sinir),
    () => Duzenek.OlcAsync(new Senaryo(Yol.Vekil, app => app.UseForwardedHeaders(Secenek(herkes: true)), Gorulen.GercekAdres)),
    note: "Tek giriş işlendi ve o giriş vekilin yazdığı gerçek adres.");

await report.MeasureAsync(
    "4) Herkese güven, ForwardLimit 1 — saldırgan doğrudan porta",
    Expectation.Exactly(N),
    () => Duzenek.OlcAsync(new Senaryo(Yol.Dogrudan, app => app.UseForwardedHeaders(Secenek(herkes: true)), Gorulen.UydurmaAdres)),
    note: "Araya vekil girmedi; en sağdaki giriş saldırganın kendi yazdığı adres. Her istek ayrı bir bölüme düştü.");

await report.MeasureAsync(
    "5) Herkese güven, ForwardLimit null — saldırgan vekilden",
    Expectation.Exactly(N),
    () => Duzenek.OlcAsync(new Senaryo(Yol.Vekil, app => app.UseForwardedHeaders(Secenek(herkes: true, limit: null)), Gorulen.UydurmaAdres)),
    note: "Sınır kalkınca ara katman gerçek adresin solundaki uydurma girişe de geçti.");

await report.MeasureAsync(
    "6) KnownProxies = 10.0.0.5, ForwardLimit null — saldırgan vekilden",
    Expectation.Exactly(Sinir),
    () => Duzenek.OlcAsync(new Senaryo(Yol.Vekil, app => app.UseForwardedHeaders(Secenek(vekil: true, limit: null)), Gorulen.GercekAdres)),
    note: "Gerçek adres güven listesinde olmadığı için yürüyüş orada durdu; sınırı güven listesi koydu.");

await report.MeasureAsync(
    "7) ASPNETCORE_FORWARDEDHEADERS_ENABLED=true — saldırgan doğrudan porta",
    Expectation.Exactly(N),
    () => Duzenek.OlcAsync(new Senaryo(Yol.Dogrudan, _ => { }, Gorulen.UydurmaAdres, OrtamDegiskeni: true)),
    note: "Kodda UseForwardedHeaders yok; ortam değişkeni ara katmanı ekledi ve güven listelerini boşalttı.");

await report.MeasureAsync(
    "8) ASPNETCORE_FORWARDEDHEADERS_ENABLED=true — saldırgan vekilden",
    Expectation.Exactly(Sinir),
    () => Duzenek.OlcAsync(new Senaryo(Yol.Vekil, _ => { }, Gorulen.GercekAdres, OrtamDegiskeni: true)),
    note: "ForwardLimit varsayılan 1 kaldı; vekilin eklediği gerçek adres alındı.");

return report.Print();

static ForwardedHeadersOptions Secenek(bool vekil = false, bool herkes = false, int? limit = 1)
{
    var secenek = new ForwardedHeadersOptions
    {
        ForwardedHeaders = ForwardedHeaders.XForwardedFor,
        ForwardLimit = limit
    };

    if (herkes)
    {
        secenek.KnownProxies.Clear();
        secenek.KnownIPNetworks.Clear();
    }

    if (vekil)
        secenek.KnownProxies.Add(Adres.Vekil);

    return secenek;
}
