using Microsoft.Extensions.Time.Testing;

namespace Lab_51_TimeProviderWorker;

internal sealed record Senaryo(
    Func<TimeProvider, TaskCompletionSource?, SayanIsci> Kur,
    bool TekAdim,
    int[] BeklenenDakikalar,
    bool IlkTurSurerken = false);

internal static class Duzenek
{
    public const int AdimSayisi = 6;

    public static readonly TimeSpan Ileri = TimeSpan.FromHours(1);

    public static readonly DateTimeOffset Baslangic = new(2026, 12, 14, 9, 0, 0, TimeSpan.Zero);

    public static async Task<int> SayAsync(Senaryo senaryo)
    {
        var zaman = new FakeTimeProvider(Baslangic);
        var kapi = senaryo.IlkTurSurerken ? new TaskCompletionSource() : null;
        using var isci = senaryo.Kur(zaman, kapi);
        using var durdur = new CancellationTokenSource();

        var calisma = isci.CalistirAsync(durdur.Token);
        try
        {
            if (calisma.IsCompleted)
                throw new InvalidOperationException("İşçi ilk turdan sonra beklemeye geçmedi.");

            if (senaryo.TekAdim)
            {
                zaman.Advance(Ileri);
            }
            else
            {
                for (var i = 0; i < AdimSayisi; i++)
                    zaman.Advance(Ileri / AdimSayisi);
            }

            kapi?.TrySetResult();
            await Task.Delay(100);

            var dakikalar = isci.Turlar.Select(t => (int)(t - Baslangic).TotalMinutes).ToArray();
            if (!dakikalar.SequenceEqual(senaryo.BeklenenDakikalar))
                throw new InvalidOperationException(
                    $"Turların gördüğü dakikalar [{string.Join(", ", dakikalar)}], beklenen [{string.Join(", ", senaryo.BeklenenDakikalar)}].");

            return dakikalar.Length;
        }
        finally
        {
            kapi?.TrySetResult();
            await durdur.CancelAsync();
            await calisma;
        }
    }
}
