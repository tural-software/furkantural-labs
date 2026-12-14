using System.Net;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Lab_56_ForwardedSpoofing;

public enum Yol
{
    Vekil,
    Dogrudan
}

public enum Gorulen
{
    GercekAdres,
    UydurmaAdres
}

public static class Adres
{
    public static readonly IPAddress Vekil = IPAddress.Parse("10.0.0.5");
    public static readonly IPAddress Saldirgan = IPAddress.Parse("198.51.100.7");

    public static IPAddress Uydurma(int sira) => IPAddress.Parse($"203.0.113.{sira}");
}

public sealed record Senaryo(
    Yol Yol,
    Action<WebApplication> Hat,
    Gorulen Gorulen,
    bool OrtamDegiskeni = false);

public static class Duzenek
{
    public const int IstekSayisi = 20;
    public const int Sinir = 5;
    public const string OrtamDegiskeni = "ASPNETCORE_FORWARDEDHEADERS_ENABLED";

    public static async Task<int> OlcAsync(Senaryo senaryo)
    {
        WebApplicationBuilder builder;
        if (senaryo.OrtamDegiskeni)
        {
            Environment.SetEnvironmentVariable(OrtamDegiskeni, "true");
            try
            {
                builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = Environments.Production });
            }
            finally
            {
                Environment.SetEnvironmentVariable(OrtamDegiskeni, null);
            }
        }
        else
        {
            builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = Environments.Production });
        }

        builder.Logging.ClearProviders();

        var dinleyiciler = new Dictionary<Yol, ListenOptions>();
        builder.WebHost.ConfigureKestrel(kestrel =>
        {
            kestrel.Listen(IPAddress.Loopback, 0, dinleyici => dinleyiciler[Yol.Vekil] = Ag(dinleyici, Adres.Vekil));
            kestrel.Listen(IPAddress.Loopback, 0, dinleyici => dinleyiciler[Yol.Dogrudan] = Ag(dinleyici, Adres.Saldirgan));
        });

        builder.Services.AddRateLimiter(secenek =>
        {
            secenek.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            secenek.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(baglam =>
                RateLimitPartition.GetFixedWindowLimiter(
                    baglam.Connection.RemoteIpAddress?.ToString() ?? "",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = Sinir,
                        Window = TimeSpan.FromHours(1),
                        QueueLimit = 0
                    }));
        });

        await using var app = builder.Build();
        senaryo.Hat(app);
        app.UseRateLimiter();
        app.MapGet("/", (HttpContext baglam) => baglam.Connection.RemoteIpAddress?.ToString() ?? "");

        await app.StartAsync();

        var port = dinleyiciler[senaryo.Yol].IPEndPoint?.Port ?? 0;
        if (port == 0)
            throw new InvalidOperationException("Dinleyicinin bağlandığı port okunamadı.");

        using var istemci = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}") };

        var gecen = 0;
        for (var sira = 1; sira <= IstekSayisi; sira++)
        {
            var uydurma = Adres.Uydurma(sira);
            var baslik = senaryo.Yol == Yol.Vekil ? $"{uydurma}, {Adres.Saldirgan}" : uydurma.ToString();

            using var istek = new HttpRequestMessage(HttpMethod.Get, "/");
            istek.Headers.TryAddWithoutValidation("X-Forwarded-For", baslik);

            using var yanit = await istemci.SendAsync(istek);

            if (yanit.StatusCode == HttpStatusCode.TooManyRequests)
                continue;

            yanit.EnsureSuccessStatusCode();
            gecen++;

            var gorulen = await yanit.Content.ReadAsStringAsync();
            var beklenen = senaryo.Gorulen == Gorulen.GercekAdres ? Adres.Saldirgan : uydurma;
            if (gorulen != beklenen.ToString())
                throw new InvalidOperationException($"{sira}. istekte uygulama {gorulen} gördü; beklenen {beklenen}.");
        }

        await app.StopAsync();
        return gecen;
    }

    private static ListenOptions Ag(ListenOptions dinleyici, IPAddress uzakAdres)
    {
        dinleyici.Use(sonraki => baglanti =>
        {
            var port = (baglanti.RemoteEndPoint as IPEndPoint)?.Port ?? 0;
            baglanti.RemoteEndPoint = new IPEndPoint(uzakAdres, port);
            return sonraki(baglanti);
        });
        return dinleyici;
    }
}
