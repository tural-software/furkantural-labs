using Microsoft.Extensions.Time.Testing;

namespace Lab_51_TimeProviderWaits;

internal sealed record Bekleyis(Func<bool> Bitti, Action? Denetle = null);

internal static class Duzenek
{
    public const int BeklemeSayisi = 10;

    public static readonly TimeSpan Sure = TimeSpan.FromMinutes(10);

    public static readonly TimeSpan Ileri = TimeSpan.FromHours(1);

    public static readonly DateTimeOffset Baslangic = new(2026, 12, 14, 9, 0, 0, TimeSpan.Zero);

    public static async Task<int> SayAsync(
        Func<SahteSaat, FakeTimeProvider, CancellationToken, Bekleyis> kur,
        Action<FakeTimeProvider>? ilerlet = null)
    {
        var saat = new SahteSaat(Baslangic.UtcDateTime);
        var zaman = new FakeTimeProvider(Baslangic);
        using var temizlik = new CancellationTokenSource();

        var bekleyisler = Enumerable.Range(0, BeklemeSayisi).Select(_ => kur(saat, zaman, temizlik.Token)).ToList();

        saat.IleriAl(Ileri);
        (ilerlet ?? (z => z.Advance(Ileri)))(zaman);

        await Task.Delay(100);

        var biten = bekleyisler.Count(b => b.Bitti());
        foreach (var bekleyis in bekleyisler)
            bekleyis.Denetle?.Invoke();

        if (saat.UtcNow != (Baslangic + Ileri).UtcDateTime || zaman.GetUtcNow() != Baslangic + Ileri)
            throw new InvalidOperationException("Saatlerden biri 1 saat ileri gitmedi.");

        await temizlik.CancelAsync();
        return biten;
    }
}
