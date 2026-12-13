using System.Collections.Concurrent;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;

namespace Lab_49_ReconnectGroups;

public sealed class Istemci : IAsyncDisposable
{
    private readonly HashSet<int> _alinan = [];
    private readonly ConcurrentDictionary<string, TaskCompletionSource> _isaretler = new();

    private Istemci(HubConnection baglanti) => Baglanti = baglanti;

    public HubConnection Baglanti { get; }
    public TaskCompletionSource YenidenBaglaniyor { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource YenidenBaglandi { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public static Istemci Olustur(int port, string kullanici, string grup, bool durumlu, bool sunucuEkler, bool yenidenKatil)
    {
        var adres = $"http://127.0.0.1:{port}/{(durumlu ? "durumlu" : "oda")}?kullanici={kullanici}";
        if (sunucuEkler)
            adres += $"&grup={grup}";

        var builder = new HubConnectionBuilder()
            .WithUrl(adres, o => o.Transports = HttpTransportType.WebSockets)
            .WithAutomaticReconnect(new SabitAralik());
        if (durumlu)
            builder = builder.WithStatefulReconnect();

        var istemci = new Istemci(builder.Build());
        var baglanti = istemci.Baglanti;

        baglanti.On<int>("Mesaj", no =>
        {
            lock (istemci._alinan)
                istemci._alinan.Add(no);
        });
        baglanti.On<string>("Isaret", jeton =>
        {
            if (istemci._isaretler.TryGetValue(jeton, out var bekleyen))
                bekleyen.TrySetResult();
        });
        baglanti.Reconnecting += _ =>
        {
            istemci.YenidenBaglaniyor.TrySetResult();
            return Task.CompletedTask;
        };
        baglanti.Reconnected += async _ =>
        {
            if (yenidenKatil)
                await baglanti.InvokeAsync("GrubaKatil", grup);

            istemci.YenidenBaglandi.TrySetResult();
        };

        return istemci;
    }

    public int Sayi(IEnumerable<int> numaralar)
    {
        lock (_alinan)
            return numaralar.Count(_alinan.Contains);
    }

    public async Task IsaretBekleAsync(Func<string, Task> gonder)
    {
        for (var deneme = 0; deneme < 150; deneme++)
        {
            var jeton = Guid.NewGuid().ToString("N");
            var bekleyen = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _isaretler[jeton] = bekleyen;
            await gonder(jeton);
            if (await Task.WhenAny(bekleyen.Task, Task.Delay(100)) == bekleyen.Task)
                return;
        }

        throw new InvalidOperationException("İşaret mesajı istemciye ulaşmadı.");
    }

    public ValueTask DisposeAsync() => Baglanti.DisposeAsync();
}

public sealed class SabitAralik : IRetryPolicy
{
    public TimeSpan? NextRetryDelay(RetryContext retryContext)
        => retryContext.PreviousRetryCount < 300 ? TimeSpan.FromMilliseconds(50) : null;
}
