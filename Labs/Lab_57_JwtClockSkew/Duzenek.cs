using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Lab_57_JwtClockSkew;

public enum Kayma
{
    SuresiDolmus,
    HenuzGecerliDegil
}

public sealed record Senaryo(Kayma Kayma, Action<TokenValidationParameters> Ayar);

public static class Duzenek
{
    public const int TokenSayisi = 10;
    public const string Yayinci = "https://kimlik.lab";
    public const string Hedef = "lab-api";
    public static readonly TimeSpan Omur = TimeSpan.FromMinutes(15);

    private static readonly SymmetricSecurityKey Anahtar = new(RandomNumberGenerator.GetBytes(32));
    private static readonly JsonWebTokenHandler Uretici = new() { SetDefaultTimesOnTokenCreation = false };

    public static TimeSpan Fark(int sira) => TimeSpan.FromSeconds(sira * 60 - 30);

    public static async Task<int> OlcAsync(Senaryo senaryo)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = Environments.Production });
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");

        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(secenek =>
            {
                var parametreler = new TokenValidationParameters
                {
                    ValidIssuer = Yayinci,
                    ValidAudience = Hedef,
                    IssuerSigningKey = Anahtar
                };
                senaryo.Ayar(parametreler);
                secenek.TokenValidationParameters = parametreler;
            });
        builder.Services.AddAuthorization();

        await using var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapGet("/", () => "ok").RequireAuthorization();

        await app.StartAsync();

        using var istemci = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };
        var simdi = DateTime.UtcNow;

        var (gecerliDurum, _) = await GonderAsync(istemci, Uret(simdi.AddMinutes(-1), simdi.AddMinutes(-1) + Omur));
        if (gecerliDurum != HttpStatusCode.OK)
            throw new InvalidOperationException($"Şu an geçerli olan token {(int)gecerliDurum} aldı; düzenek kurulamadı.");

        var retGerekcesi = senaryo.Kayma == Kayma.SuresiDolmus ? "The token expired at" : "The token is not valid before";

        var kabul = 0;
        for (var sira = 1; sira <= TokenSayisi; sira++)
        {
            var fark = Fark(sira);
            var token = senaryo.Kayma == Kayma.SuresiDolmus
                ? Uret(simdi - fark - Omur, simdi - fark)
                : Uret(simdi + fark, simdi + fark + Omur);

            var (durum, gerekce) = await GonderAsync(istemci, token);

            if (durum == HttpStatusCode.OK)
            {
                kabul++;
                continue;
            }

            if (durum != HttpStatusCode.Unauthorized || !gerekce.Contains(retGerekcesi, StringComparison.Ordinal))
                throw new InvalidOperationException($"{sira}. token {(int)durum} aldı ve gerekçe beklenen değil: {gerekce}");
        }

        await app.StopAsync();
        return kabul;
    }

    private static string Uret(DateTime baslangic, DateTime bitis) => Uretici.CreateToken(new SecurityTokenDescriptor
    {
        Issuer = Yayinci,
        Audience = Hedef,
        Subject = new ClaimsIdentity([new Claim("sub", "42")]),
        IssuedAt = baslangic,
        NotBefore = baslangic,
        Expires = bitis,
        SigningCredentials = new SigningCredentials(Anahtar, SecurityAlgorithms.HmacSha256)
    });

    private static async Task<(HttpStatusCode Durum, string Gerekce)> GonderAsync(HttpClient istemci, string token)
    {
        using var istek = new HttpRequestMessage(HttpMethod.Get, "/");
        istek.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var yanit = await istemci.SendAsync(istek);
        return (yanit.StatusCode, yanit.Headers.WwwAuthenticate.ToString());
    }
}
