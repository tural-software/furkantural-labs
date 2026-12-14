using Microsoft.Extensions.Hosting;

namespace Lab_51_TimeProviderWorker;

internal abstract class SayanIsci(TimeProvider zaman, TaskCompletionSource? ilkTurKapisi) : BackgroundService
{
    public static readonly TimeSpan Aralik = TimeSpan.FromMinutes(10);

    private readonly List<DateTimeOffset> _turlar = [];

    protected TimeProvider Zaman { get; } = zaman;

    public IReadOnlyList<DateTimeOffset> Turlar
    {
        get
        {
            lock (_turlar)
                return [.. _turlar];
        }
    }

    public Task CalistirAsync(CancellationToken stoppingToken) => ExecuteAsync(stoppingToken);

    protected async Task TurAsync()
    {
        bool ilk;
        lock (_turlar)
        {
            _turlar.Add(Zaman.GetUtcNow());
            ilk = _turlar.Count == 1;
        }

        if (ilk && ilkTurKapisi is not null)
            await ilkTurKapisi.Task;
    }
}

internal sealed class GercekGecikmeliIsci(TimeProvider zaman, TaskCompletionSource? kapi) : SayanIsci(zaman, kapi)
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            await TurAsync();

            try
            {
                await Task.Delay(Aralik, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }
}

internal sealed class GecikmeliIsci(TimeProvider zaman, TaskCompletionSource? kapi) : SayanIsci(zaman, kapi)
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            await TurAsync();

            try
            {
                await Task.Delay(Aralik, Zaman, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }
}

internal sealed class PeriyodikIsci(TimeProvider zaman, TaskCompletionSource? kapi) : SayanIsci(zaman, kapi)
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var zamanlayici = new PeriodicTimer(Aralik, Zaman);
        try
        {
            do
            {
                await TurAsync();
            }
            while (await zamanlayici.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
        }
    }
}
