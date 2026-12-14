using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Lab_56_ForwardedClientIp;

public enum Yol
{
    YerelVekil,
    AgdakiVekil
}

public static class Adres
{
    public static readonly IPAddress AgdakiVekil = IPAddress.Parse("10.0.0.5");
    public static readonly IPAddress Cdn = IPAddress.Parse("192.0.2.10");
    public static readonly IPNetwork CdnAgi = IPNetwork.Parse("192.0.2.0/24");

    public static IPAddress Istemci(int sira) => IPAddress.Parse($"203.0.113.{sira}");
}

public sealed record Senaryo(
    Yol Yol,
    Func<IPAddress, string> Baslik,
    Action<WebApplication> Hat,
    IPAddress? Gorulen = null);

public static class Duzenek
{
    public const int IstemciSayisi = 10;
    public const string GorulenAnahtari = "gorulen";

    public static async Task<int> OlcAsync(Senaryo senaryo)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = Environments.Production });
        builder.Logging.ClearProviders();

        var dinleyiciler = new Dictionary<Yol, ListenOptions>();
        builder.WebHost.ConfigureKestrel(kestrel =>
        {
            kestrel.Listen(IPAddress.Loopback, 0, dinleyici => dinleyiciler[Yol.YerelVekil] = dinleyici);
            kestrel.Listen(IPAddress.Loopback, 0, dinleyici =>
            {
                dinleyici.Use(sonraki => baglanti =>
                {
                    var port = (baglanti.RemoteEndPoint as IPEndPoint)?.Port ?? 0;
                    baglanti.RemoteEndPoint = new IPEndPoint(Adres.AgdakiVekil, port);
                    return sonraki(baglanti);
                });
                dinleyiciler[Yol.AgdakiVekil] = dinleyici;
            });
        });

        await using var app = builder.Build();
        senaryo.Hat(app);
        app.MapGet("/ip", (HttpContext baglam) =>
        {
            var adres = baglam.Items.TryGetValue(GorulenAnahtari, out var kayitli) && kayitli is IPAddress onceki
                ? onceki
                : baglam.Connection.RemoteIpAddress;
            return adres?.ToString() ?? "";
        });

        await app.StartAsync();

        var port = dinleyiciler[senaryo.Yol].IPEndPoint?.Port ?? 0;
        if (port == 0)
            throw new InvalidOperationException("Dinleyicinin bağlandığı port okunamadı.");

        using var istemci = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}") };

        var dogru = 0;
        for (var sira = 1; sira <= IstemciSayisi; sira++)
        {
            var gercek = Adres.Istemci(sira);

            using var istek = new HttpRequestMessage(HttpMethod.Get, "/ip");
            istek.Headers.TryAddWithoutValidation("X-Forwarded-For", senaryo.Baslik(gercek));

            using var yanit = await istemci.SendAsync(istek);
            yanit.EnsureSuccessStatusCode();
            var gorulen = await yanit.Content.ReadAsStringAsync();

            if (gorulen == gercek.ToString())
            {
                dogru++;
                continue;
            }

            if (senaryo.Gorulen is null || gorulen != senaryo.Gorulen.ToString())
                throw new InvalidOperationException(
                    $"{gercek} adresli istemci için uygulama {gorulen} gördü; beklenen {senaryo.Gorulen?.ToString() ?? gercek.ToString()}.");
        }

        await app.StopAsync();
        return dogru;
    }
}
