using FurkanTural_Labs_Host;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;

namespace Lab_60_CapturedHttpContext;

public enum Yakalanan
{
    HttpContext,
    Erisimci,
    Basliklar,
    Kullanici,
    KopyalananAd
}

public enum Pencere
{
    IstekIcinde,
    BaglantiKapandiktan,
    SonrakiIstekSirasinda
}

public enum Okunan
{
    Dogru,
    SonrakiIsteginKullanicisi,
    Bos,
    Istisna
}

public sealed record Senaryo(bool ErisimciKayitli, Yakalanan Yakalanan, Pencere Pencere, Okunan Beklenen);

public sealed record Okuma(string? Ad, bool Istisna);

public sealed class ArkaPlan
{
    private readonly List<Okunan> _okunanlar = [];
    private readonly List<bool> _ayniNesne = [];
    private TaskCompletionSource? _kapi;
    private Task<Okuma>? _is;
    private string? _sahibi;
    private HttpContext? _baslatanBaglam;

    public IReadOnlyList<Okunan> Okunanlar => _okunanlar;

    public IReadOnlyList<bool> AyniNesne => _ayniNesne;

    public void Baslat(HttpContext baslatan, Func<string?> oku)
    {
        if (_kapi is not null)
            throw new InvalidOperationException("Önceki arka plan işi hiç çalıştırılmadı.");

        var kapi = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        _sahibi = baslatan.User.Identity?.Name
            ?? throw new InvalidOperationException("İsteğin kullanıcısı yok; kimlik doğrulama çalışmadı.");
        _baslatanBaglam = baslatan;
        _kapi = kapi;

        _is = Task.Run(async () =>
        {
            await kapi.Task;

            try
            {
                return new Okuma(oku(), Istisna: false);
            }
            catch (ObjectDisposedException)
            {
                return new Okuma(null, Istisna: true);
            }
        });
    }

    public async Task CalistirAsync(HttpContext? simdiki)
    {
        var kapi = Interlocked.Exchange(ref _kapi, null)
            ?? throw new InvalidOperationException("Bekleyen arka plan işi yok.");

        kapi.SetResult();
        var okuma = await _is!;

        if (simdiki is not null)
            _ayniNesne.Add(ReferenceEquals(simdiki, _baslatanBaglam));

        _okunanlar.Add(Siniflandir(okuma, simdiki?.User.Identity?.Name));
    }

    private Okunan Siniflandir(Okuma okuma, string? simdikiKullanici)
    {
        if (okuma.Istisna)
            return Okunan.Istisna;

        if (string.IsNullOrEmpty(okuma.Ad))
            return Okunan.Bos;

        if (okuma.Ad == _sahibi)
            return Okunan.Dogru;

        if (okuma.Ad == simdikiKullanici)
            return Okunan.SonrakiIsteginKullanicisi;

        throw new InvalidOperationException($"Arka plan işi ne isteğin ne de sonrakinin kullanıcısını okudu: {okuma.Ad}");
    }
}

public static class Duzenek
{
    public const int IsSayisi = 10;

    public static async Task<int> OlcAsync(Senaryo senaryo)
    {
        await using var app = await LabsWebHost.StartAsync(
            configure: Yapilandir,
            configureServices: builder =>
            {
                builder.WebHost.ConfigureKestrel(kestrel =>
                    kestrel.ConfigureEndpointDefaults(dinleyici => dinleyici.Protocols = HttpProtocols.Http1));

                builder.Services.AddLabAuthentication();
                builder.Services.AddSingleton(senaryo);
                builder.Services.AddSingleton<ArkaPlan>();

                if (senaryo.ErisimciKayitli)
                    builder.Services.AddHttpContextAccessor();
            });

        var kayitli = app.Services.GetService<IHttpContextAccessor>() is not null;
        if (kayitli != senaryo.ErisimciKayitli)
            throw new InvalidOperationException($"IHttpContextAccessor kaydı beklenen değil: {kayitli}.");

        var arkaPlan = app.Services.GetRequiredService<ArkaPlan>();

        for (var sira = 1; sira <= IsSayisi; sira++)
        {
            using var baglanti = await HamBaglanti.AcAsync(app.BaseAddress);
            var kapat = senaryo.Pencere == Pencere.BaglantiKapandiktan;

            var durum = await baglanti.GonderAsync("/is", $"ayse-{sira}", LabAuthenticationHandler.UserHeader, kapat);
            if (durum != StatusCodes.Status202Accepted)
                throw new InvalidOperationException($"{sira}. iş isteği {durum} aldı.");

            switch (senaryo.Pencere)
            {
                case Pencere.IstekIcinde:
                    break;

                case Pencere.BaglantiKapandiktan:
                    await baglanti.KapanmasiniBekleAsync();
                    await arkaPlan.CalistirAsync(simdiki: null);
                    break;

                case Pencere.SonrakiIstekSirasinda:
                    durum = await baglanti.GonderAsync("/sonraki", $"mehmet-{sira}", LabAuthenticationHandler.UserHeader, kapat: false);
                    if (durum != StatusCodes.Status204NoContent)
                        throw new InvalidOperationException($"{sira}. sonraki istek {durum} aldı.");
                    break;

                default:
                    throw new ArgumentOutOfRangeException(nameof(senaryo));
            }
        }

        Denetle(senaryo, arkaPlan);
        return arkaPlan.Okunanlar.Count(o => o == Okunan.Dogru);
    }

    private static void Yapilandir(WebApplication app)
    {
        app.UseAuthentication();

        app.MapPost("/is", async (HttpContext http, Senaryo senaryo, ArkaPlan arkaPlan) =>
        {
            arkaPlan.Baslat(http, Okuyucu(http, senaryo.Yakalanan));

            if (senaryo.Pencere == Pencere.IstekIcinde)
                await arkaPlan.CalistirAsync(simdiki: null);

            return Results.Accepted();
        });

        app.MapPost("/sonraki", async (HttpContext http, ArkaPlan arkaPlan) =>
        {
            await arkaPlan.CalistirAsync(simdiki: http);
            return Results.NoContent();
        });
    }

    private static Func<string?> Okuyucu(HttpContext http, Yakalanan yakalanan)
    {
        switch (yakalanan)
        {
            case Yakalanan.HttpContext:
                return () => http.User.Identity?.Name;

            case Yakalanan.Erisimci:
                var erisimci = http.RequestServices.GetRequiredService<IHttpContextAccessor>();
                return () => erisimci.HttpContext is { } baglam
                    ? baglam.User.Identity?.Name ?? "(bağlam var, ad yok)"
                    : null;

            case Yakalanan.Basliklar:
                var basliklar = http.Request.Headers;
                return () => basliklar[LabAuthenticationHandler.UserHeader].ToString();

            case Yakalanan.Kullanici:
                var kullanici = http.User;
                return () => kullanici.Identity?.Name;

            case Yakalanan.KopyalananAd:
                var ad = http.User.Identity?.Name;
                return () => ad;

            default:
                throw new ArgumentOutOfRangeException(nameof(yakalanan));
        }
    }

    private static void Denetle(Senaryo senaryo, ArkaPlan arkaPlan)
    {
        if (arkaPlan.Okunanlar.Count != IsSayisi)
            throw new InvalidOperationException($"{IsSayisi} iş bekleniyordu, {arkaPlan.Okunanlar.Count} iş çalıştı.");

        var beklenmeyen = arkaPlan.Okunanlar
            .Where(o => o != Okunan.Dogru && o != senaryo.Beklenen)
            .GroupBy(o => o)
            .Select(g => $"{g.Key} × {g.Count()}")
            .ToList();

        if (beklenmeyen.Count > 0)
            throw new InvalidOperationException($"Beklenmeyen okuma: {string.Join(", ", beklenmeyen)}.");

        if (senaryo.Pencere != Pencere.SonrakiIstekSirasinda)
            return;

        var ayni = arkaPlan.AyniNesne.Count(a => a);
        var beklenenAyni = senaryo.ErisimciKayitli ? 0 : IsSayisi;
        if (ayni != beklenenAyni)
            throw new InvalidOperationException(
                $"Sonraki istek {IsSayisi} işin {ayni}'inde aynı HttpContext nesnesini aldı; {beklenenAyni} bekleniyordu.");
    }
}
