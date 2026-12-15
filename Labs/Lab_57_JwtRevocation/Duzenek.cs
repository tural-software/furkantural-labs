using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Lab_57_JwtRevocation;

public enum Denetim
{
    Yok,
    Depo,
    Onbellek,
    OnbellekCikistaSiliniyor
}

public enum Token
{
    Eski,
    YeniGiris
}

public sealed record Senaryo(Denetim Denetim, Token Token, bool IkinciSunucu = false);

public sealed class DamgaDeposu
{
    private readonly ConcurrentDictionary<string, string> _damgalar = new();

    public string Oku(string kullanici) => _damgalar.GetOrAdd(kullanici, _ => Yeni());

    public void Yenile(string kullanici) => _damgalar[kullanici] = Yeni();

    private static string Yeni() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
}

public sealed class Sunucu(WebApplication app, HttpClient istemci) : IAsyncDisposable
{
    public HttpClient Istemci { get; } = istemci;

    public async ValueTask DisposeAsync()
    {
        Istemci.Dispose();
        await app.StopAsync();
        await app.DisposeAsync();
    }
}

public static class Duzenek
{
    public const int IstekSayisi = 10;
    public const string Kullanici = "42";
    public const string Yayinci = "https://kimlik.lab";
    public const string Hedef = "lab-api";
    public static readonly TimeSpan Omur = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan OnbellekSuresi = TimeSpan.FromMinutes(1);

    private static readonly SymmetricSecurityKey Anahtar = new(RandomNumberGenerator.GetBytes(32));
    private static readonly JsonWebTokenHandler Uretici = new();

    public static async Task<int> OlcAsync(Senaryo senaryo)
    {
        var depo = new DamgaDeposu();

        await using var birinci = await KurAsync(senaryo.Denetim, depo);
        await using var ikinci = senaryo.IkinciSunucu ? await KurAsync(senaryo.Denetim, depo) : null;

        var eski = Uret(depo.Oku(Kullanici));

        foreach (var sunucu in new[] { birinci, ikinci })
        {
            if (sunucu is null)
                continue;

            var (onceki, _) = await GonderAsync(sunucu.Istemci, HttpMethod.Get, "/", eski);
            if (onceki != HttpStatusCode.OK)
                throw new InvalidOperationException($"Çıkıştan önce eski token {(int)onceki} aldı; düzenek kurulamadı.");
        }

        var (cikis, _) = await GonderAsync(birinci.Istemci, HttpMethod.Post, "/cikis", eski);
        if (cikis != HttpStatusCode.NoContent)
            throw new InvalidOperationException($"Çıkış isteği {(int)cikis} aldı; düzenek kurulamadı.");

        var token = senaryo.Token == Token.Eski ? eski : Uret(depo.Oku(Kullanici));
        var hedef = ikinci ?? birinci;

        var kabul = 0;
        for (var sira = 1; sira <= IstekSayisi; sira++)
        {
            var (durum, gerekce) = await GonderAsync(hedef.Istemci, HttpMethod.Get, "/", token);

            if (durum == HttpStatusCode.OK)
            {
                kabul++;
                continue;
            }

            if (durum != HttpStatusCode.Unauthorized || !gerekce.Contains("invalid_token", StringComparison.Ordinal))
                throw new InvalidOperationException($"{sira}. istek {(int)durum} aldı ve gerekçe beklenen değil: {gerekce}");
        }

        return kabul;
    }

    private static async Task<Sunucu> KurAsync(Denetim denetim, DamgaDeposu depo)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = Environments.Production });
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");

        builder.Services.AddSingleton(depo);
        builder.Services.AddMemoryCache();
        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(secenek =>
            {
                secenek.MapInboundClaims = false;
                secenek.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = Yayinci,
                    ValidAudience = Hedef,
                    IssuerSigningKey = Anahtar
                };

                if (denetim != Denetim.Yok)
                {
                    secenek.Events = new JwtBearerEvents
                    {
                        OnTokenValidated = baglam =>
                        {
                            Denetle(baglam, denetim);
                            return Task.CompletedTask;
                        }
                    };
                }
            });
        builder.Services.AddAuthorization();

        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();

        app.MapGet("/", () => "ok").RequireAuthorization();
        app.MapPost("/cikis", (ClaimsPrincipal kullanici, DamgaDeposu damgalar, IMemoryCache onbellek) =>
        {
            var sub = kullanici.FindFirstValue("sub")!;
            damgalar.Yenile(sub);

            if (denetim == Denetim.OnbellekCikistaSiliniyor)
                onbellek.Remove(OnbellekAnahtari(sub));

            return Results.NoContent();
        }).RequireAuthorization();

        await app.StartAsync();
        return new Sunucu(app, new HttpClient { BaseAddress = new Uri(app.Urls.First()) });
    }

    private static void Denetle(TokenValidatedContext baglam, Denetim denetim)
    {
        var sub = baglam.Principal?.FindFirstValue("sub");
        var damga = baglam.Principal?.FindFirstValue("stamp");
        if (sub is null || damga is null)
        {
            baglam.Fail("Token'da kullanıcı ya da damga yok.");
            return;
        }

        var servisler = baglam.HttpContext.RequestServices;
        var depo = servisler.GetRequiredService<DamgaDeposu>();

        var guncel = denetim == Denetim.Depo
            ? depo.Oku(sub)
            : servisler.GetRequiredService<IMemoryCache>().GetOrCreate(OnbellekAnahtari(sub), giris =>
            {
                giris.AbsoluteExpirationRelativeToNow = OnbellekSuresi;
                return depo.Oku(sub);
            });

        if (!string.Equals(guncel, damga, StringComparison.Ordinal))
            baglam.Fail("Oturum sonlandırılmış.");
    }

    private static string OnbellekAnahtari(string sub) => $"damga:{sub}";

    private static string Uret(string damga)
    {
        var simdi = DateTime.UtcNow;
        return Uretici.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Yayinci,
            Audience = Hedef,
            Subject = new ClaimsIdentity([new Claim("sub", Kullanici), new Claim("stamp", damga)]),
            IssuedAt = simdi,
            NotBefore = simdi,
            Expires = simdi + Omur,
            SigningCredentials = new SigningCredentials(Anahtar, SecurityAlgorithms.HmacSha256)
        });
    }

    private static async Task<(HttpStatusCode Durum, string Gerekce)> GonderAsync(
        HttpClient istemci, HttpMethod yontem, string yol, string token)
    {
        using var istek = new HttpRequestMessage(yontem, yol);
        istek.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var yanit = await istemci.SendAsync(istek);
        return (yanit.StatusCode, yanit.Headers.WwwAuthenticate.ToString());
    }
}
