using System.Net;
using FurkanTural_Labs_Application.Diagnostics;
using Lab_56_ForwardedClientIp;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;

Environment.SetEnvironmentVariable("ASPNETCORE_FORWARDEDHEADERS_ENABLED", null);

const int N = Duzenek.IstemciSayisi;

var report = new LabReport(
    title: "Lab_56 — X-Forwarded-For: vekilin arkasındaki 10 istemcinin kaçı uygulamaya kendi IP'siyle ulaştı",
    claim: "Her senaryoda aynı süreçte bir Kestrel kuruluyor. İki dinleyicisi iki ağ yolunu temsil ediyor: birinde bağlantının " +
           "uzak adresi 127.0.0.1 kalıyor (vekil aynı makinede), ötekinde bağlantı ara katmanı onu 10.0.0.5 yapıyor (vekil ağda). " +
           "10 istemci (203.0.113.1–10) birer istek gönderiyor; vekil her isteğe istemcinin adresini X-Forwarded-For'un sonuna " +
           "ekleyerek iletiyor, CDN'li senaryolarda başlık 'istemci, 192.0.2.10'. Uç, uygulamanın gördüğü RemoteIpAddress'i " +
           "döndürüyor. Ölçülen şey, uygulamaya istemcinin kendi adresiyle ulaşan istek. Ulaşmayanların hepsinin beklenen yanlış " +
           "adresi (vekil ya da CDN) gösterdiği de denetleniyor.",
    metric: "Doğru IP");

await report.MeasureAsync(
    "1) UseForwardedHeaders yok — vekil aynı makinede",
    Expectation.Exactly(0),
    () => Duzenek.OlcAsync(new Senaryo(Yol.YerelVekil, TekVekil, _ => { }, IPAddress.Loopback)),
    note: "Uygulama 10 istemcinin 10'unu da vekilin adresiyle, 127.0.0.1 olarak gördü.");

await report.MeasureAsync(
    "2) UseForwardedHeaders(), seçenek verilmedi — vekil aynı makinede",
    Expectation.Exactly(0),
    () => Duzenek.OlcAsync(new Senaryo(Yol.YerelVekil, TekVekil, app => app.UseForwardedHeaders(), IPAddress.Loopback)),
    note: "ForwardedHeaders seçeneğinin varsayılanı None; ara katman hatta ama hiçbir başlığı işlemedi.");

await report.MeasureAsync(
    "3) ForwardedHeaders = XForwardedFor — vekil aynı makinede",
    Expectation.Exactly(N),
    () => Duzenek.OlcAsync(new Senaryo(Yol.YerelVekil, TekVekil, app => app.UseForwardedHeaders(Secenek()))),
    note: "Varsayılan güven listesi geri döngü adreslerini kapsıyor; 127.0.0.1'deki vekilin başlığı kabul edildi.");

await report.MeasureAsync(
    "4) ForwardedHeaders = XForwardedFor — vekil 10.0.0.5'te",
    Expectation.Exactly(0),
    () => Duzenek.OlcAsync(new Senaryo(Yol.AgdakiVekil, TekVekil, app => app.UseForwardedHeaders(Secenek()), Adres.AgdakiVekil)),
    note: "10.0.0.5 güven listesinde yok; başlık yok sayıldı ve uygulama vekilin adresini gördü.");

await report.MeasureAsync(
    "5) KnownProxies'e 10.0.0.5 eklendi",
    Expectation.Exactly(N),
    () => Duzenek.OlcAsync(new Senaryo(Yol.AgdakiVekil, TekVekil, app => app.UseForwardedHeaders(Secenek(vekil: true)))),
    note: "Vekil güvenilir olunca başlığın en sağındaki giriş, yani istemcinin adresi alındı.");

await report.MeasureAsync(
    "6) CDN + vekil — ForwardLimit 1 (varsayılan)",
    Expectation.Exactly(0),
    () => Duzenek.OlcAsync(new Senaryo(Yol.AgdakiVekil, CdnVeVekil, app => app.UseForwardedHeaders(Secenek(vekil: true)), Adres.Cdn)),
    note: "Ara katman yalnızca en sağdaki girişi işledi; o giriş CDN'in adresi.");

await report.MeasureAsync(
    "7) CDN + vekil — ForwardLimit 2, CDN ağı güven listesinde değil",
    Expectation.Exactly(0),
    () => Duzenek.OlcAsync(new Senaryo(Yol.AgdakiVekil, CdnVeVekil, app => app.UseForwardedHeaders(Secenek(vekil: true, limit: 2)), Adres.Cdn)),
    note: "İkinci girişe geçmeden önce CDN'in adresinin güvenilir olup olmadığına bakıldı; değildi ve işlem durdu.");

await report.MeasureAsync(
    "8) CDN + vekil — ForwardLimit 2, CDN ağı KnownIPNetworks'te",
    Expectation.Exactly(N),
    () => Duzenek.OlcAsync(new Senaryo(Yol.AgdakiVekil, CdnVeVekil, app => app.UseForwardedHeaders(Secenek(vekil: true, cdn: true, limit: 2)))),
    note: "Her iki atlama da güvenilir; ara katman başlığı iki giriş geriye yürüyüp istemcinin adresine ulaştı.");

await report.MeasureAsync(
    "9) 5. senaryonun ayarı, IP'yi okuyan ara katman UseForwardedHeaders'tan önce",
    Expectation.Exactly(0),
    () => Duzenek.OlcAsync(new Senaryo(
        Yol.AgdakiVekil,
        TekVekil,
        app =>
        {
            app.Use(async (baglam, sonraki) =>
            {
                baglam.Items[Duzenek.GorulenAnahtari] = baglam.Connection.RemoteIpAddress;
                await sonraki(baglam);
            });
            app.UseForwardedHeaders(Secenek(vekil: true));
        },
        Adres.AgdakiVekil)),
    note: "Adres, ara katman onu değiştirmeden önce okundu; okuyan ara katman 10 isteğin 10'unda vekili gördü.");

return report.Print();

static string TekVekil(IPAddress istemci) => istemci.ToString();

static string CdnVeVekil(IPAddress istemci) => $"{istemci}, {Adres.Cdn}";

static ForwardedHeadersOptions Secenek(bool vekil = false, bool cdn = false, int? limit = 1)
{
    var secenek = new ForwardedHeadersOptions
    {
        ForwardedHeaders = ForwardedHeaders.XForwardedFor,
        ForwardLimit = limit
    };

    if (vekil)
        secenek.KnownProxies.Add(Adres.AgdakiVekil);

    if (cdn)
        secenek.KnownIPNetworks.Add(Adres.CdnAgi);

    return secenek;
}
