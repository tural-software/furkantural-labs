using System.Collections.Concurrent;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;

namespace Lab_49_ReconnectWindow;

public sealed class Istemci : IAsyncDisposable
{
    private readonly HashSet<int> _alinan = [];
    private readonly ConcurrentDictionary<string, TaskCompletionSource> _isaretler = new();
    private int _sonNo;

    private Istemci(HubConnection baglanti) => Baglanti = baglanti;

    public HubConnection Baglanti { get; }
    public TaskCompletionSource YenidenBaglaniyor { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource YenidenBaglandi { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public static Istemci Olustur(int port, string kullanici, bool durumlu, bool okunmamis, bool kacirilanlariIste)
    {
        var adres = $"http://127.0.0.1:{port}/{(durumlu ? "durumlu" : "sohbet")}?kullanici={kullanici}";
        if (okunmamis)
            adres += "&okunmamis=1";

        var builder = new HubConnectionBuilder()
            .WithUrl(adres, o => o.Transports = HttpTransportType.WebSockets)
            .WithAutomaticReconnect(new SabitAralik());
        if (durumlu)
            builder = builder.WithStatefulReconnect();

        var istemci = new Istemci(builder.Build());
        var baglanti = istemci.Baglanti;

        baglanti.On<int>("Mesaj", no =>
        {
            istemci.Al(no);
            _ = istemci.OkunduAsync(no);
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
            if (kacirilanlariIste)
                foreach (var no in await baglanti.InvokeAsync<int[]>("Kacirilanlar", istemci.SonNo))
                    istemci.Al(no);

            istemci.YenidenBaglandi.TrySetResult();
        };

        return istemci;
    }

    public int SonNo
    {
        get
        {
            lock (_alinan)
                return _sonNo;
        }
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

    private void Al(int no)
    {
        lock (_alinan)
        {
            _alinan.Add(no);
            _sonNo = Math.Max(_sonNo, no);
        }
    }

    private async Task OkunduAsync(int no)
    {
        try
        {
            await Baglanti.SendAsync("Okundu", no);
        }
        catch (Exception)
        {
        }
    }
}

public sealed class SabitAralik : IRetryPolicy
{
    public TimeSpan? NextRetryDelay(RetryContext retryContext)
        => retryContext.PreviousRetryCount < 300 ? TimeSpan.FromMilliseconds(50) : null;
}
