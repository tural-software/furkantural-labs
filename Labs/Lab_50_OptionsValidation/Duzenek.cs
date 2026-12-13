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

namespace Lab_50_OptionsValidation;

public sealed record Senaryo(
    IReadOnlyDictionary<string, string?> Ayarlar,
    Action<WebApplicationBuilder> Kaydet,
    Func<IServiceProvider, string> Oku,
    string Dogru,
    Type? BaslatmaHatasi = null,
    string? GorulenDeger = null,
    bool SunucuHatasi = false);

public static class Duzenek
{
    public const int IstekSayisi = 10;

    public static async Task<int> OlcAsync(Senaryo senaryo)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = Environments.Production });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Configuration.Sources.Clear();
        builder.Configuration.AddInMemoryCollection(senaryo.Ayarlar);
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

        try
        {
            await app.StartAsync();
        }
        catch (Exception hata) when (senaryo.BaslatmaHatasi is not null)
        {
            if (hata.GetType() != senaryo.BaslatmaHatasi)
                throw new InvalidOperationException(
                    $"Uygulama {senaryo.BaslatmaHatasi.Name} ile değil {hata.GetType().Name} ile durdu.", hata);

            return 0;
        }

        if (senaryo.BaslatmaHatasi is not null)
            throw new InvalidOperationException("Uygulamanın başlamaması bekleniyordu ama başladı.");

        var adres = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        using var istemci = new HttpClient { BaseAddress = new Uri(adres) };

        var ulasan = 0;
        for (var i = 0; i < IstekSayisi; i++)
        {
            using var yanit = await istemci.GetAsync("/ayar");
            var govde = await yanit.Content.ReadAsStringAsync();
            if (yanit.IsSuccessStatusCode && govde == senaryo.Dogru)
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
}
