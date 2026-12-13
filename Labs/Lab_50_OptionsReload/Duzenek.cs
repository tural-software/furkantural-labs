using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Lab_50_OptionsReload;

public sealed record Senaryo(
    Action<WebApplicationBuilder> Kaydet,
    Func<IServiceProvider, string> Oku,
    bool YuklemeHatasi,
    string? GorulenDeger = null,
    bool SunucuHatasi = false,
    bool OnceOku = true,
    Action<IServiceProvider>? Hazirla = null);

public static class Duzenek
{
    public const int IstekSayisi = 10;
    public const string DogruAdres = "https://api.ornek.test";

    public static async Task<int> OlcAsync(Senaryo senaryo)
    {
        var kaynak = new DegisenKaynak(new Dictionary<string, string?> { ["Api:TabanAdres"] = DogruAdres });

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = Environments.Production });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Configuration.Sources.Clear();
        ((IConfigurationBuilder)builder.Configuration).Add(kaynak);
        senaryo.Kaydet(builder);

        await using var app = builder.Build();
        app.Use(async (baglam, sonraki) =>
        {
            try
            {
                await sonraki(baglam);
            }
            catch (Exception hata)
            {
                baglam.Response.StatusCode = StatusCodes.Status500InternalServerError;
                await baglam.Response.WriteAsync(hata.GetType().Name);
            }
        });
        app.MapGet("/ayar", (HttpContext baglam) => senaryo.Oku(baglam.RequestServices));
        await app.StartAsync();
        senaryo.Hazirla?.Invoke(app.Services);

        var adres = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        using var istemci = new HttpClient { BaseAddress = new Uri(adres) };

        if (senaryo.OnceOku)
        {
            using var once = await istemci.GetAsync("/ayar");
            var govde = await once.Content.ReadAsStringAsync();
            if (!once.IsSuccessStatusCode || govde != DogruAdres)
                throw new InvalidOperationException($"Yeniden yüklemeden önce doğru adres okunamadı: {(int)once.StatusCode} '{govde}'.");
        }

        Exception? yuklemeHatasi = null;
        try
        {
            kaynak.Degistir("Api:TabanAdres", "");
        }
        catch (Exception hata)
        {
            yuklemeHatasi = hata;
        }

        if (senaryo.YuklemeHatasi != (yuklemeHatasi is not null))
            throw new InvalidOperationException(
                $"Yeniden yükleme çağrısının {(senaryo.YuklemeHatasi ? "hata fırlatması" : "sessiz dönmesi")} bekleniyordu.",
                yuklemeHatasi);

        if (yuklemeHatasi is not null && !IcindeDogrulamaHatasiVar(yuklemeHatasi))
            throw new InvalidOperationException("Yeniden yükleme hatası OptionsValidationException taşımıyor.", yuklemeHatasi);

        var ulasan = 0;
        for (var i = 0; i < IstekSayisi; i++)
        {
            using var yanit = await istemci.GetAsync("/ayar");
            var govde = await yanit.Content.ReadAsStringAsync();
            if (yanit.IsSuccessStatusCode && govde == DogruAdres)
                continue;

            ulasan++;

            if (senaryo.SunucuHatasi && ((int)yanit.StatusCode != StatusCodes.Status500InternalServerError
                                         || govde != nameof(OptionsValidationException)))
                throw new InvalidOperationException(
                    $"500 ve OptionsValidationException bekleniyordu, {(int)yanit.StatusCode} ve '{govde}' geldi.");

            if (!senaryo.SunucuHatasi && (!yanit.IsSuccessStatusCode || govde != senaryo.GorulenDeger))
                throw new InvalidOperationException(
                    $"200 ve '{senaryo.GorulenDeger}' bekleniyordu, {(int)yanit.StatusCode} ve '{govde}' geldi.");
        }

        await app.StopAsync();
        return ulasan;
    }

    private static bool IcindeDogrulamaHatasiVar(Exception hata) => hata switch
    {
        OptionsValidationException => true,
        AggregateException toplu => toplu.InnerExceptions.Any(IcindeDogrulamaHatasiVar),
        _ => hata.InnerException is not null && IcindeDogrulamaHatasiVar(hata.InnerException),
    };
}
