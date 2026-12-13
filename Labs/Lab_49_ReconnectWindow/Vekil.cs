using System.Net;
using System.Net.Sockets;

namespace Lab_49_ReconnectWindow;

public enum Kesinti
{
    Bekletir,
    Reddeder
}

public sealed class Vekil(int hedefPort) : IAsyncDisposable
{
    private readonly TcpListener _dinleyici = new(IPAddress.Loopback, 0);
    private readonly List<TcpClient> _acik = [];
    private TaskCompletionSource _acilis = AcikKapi();
    private volatile bool _reddet;

    public int Port => ((IPEndPoint)_dinleyici.LocalEndpoint).Port;

    public void Baslat()
    {
        _dinleyici.Start();
        _ = Task.Run(KabulEtAsync);
    }

    public void Kes(Kesinti kesinti)
    {
        _reddet = kesinti == Kesinti.Reddeder;
        _acilis = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_acik)
        {
            foreach (var soket in _acik)
                SertKapat(soket);
            _acik.Clear();
        }
    }

    public void Ac()
    {
        _reddet = false;
        _acilis.TrySetResult();
    }

    public ValueTask DisposeAsync()
    {
        Kes(Kesinti.Reddeder);
        _dinleyici.Stop();
        return ValueTask.CompletedTask;
    }

    private async Task KabulEtAsync()
    {
        while (true)
        {
            TcpClient istemci;
            try
            {
                istemci = await _dinleyici.AcceptTcpClientAsync();
            }
            catch (Exception)
            {
                return;
            }

            _ = BaglaAsync(istemci);
        }
    }

    private async Task BaglaAsync(TcpClient istemci)
    {
        if (_reddet)
        {
            SertKapat(istemci);
            return;
        }

        await _acilis.Task;

        var sunucu = new TcpClient();
        await sunucu.ConnectAsync(IPAddress.Loopback, hedefPort);
        lock (_acik)
        {
            _acik.Add(istemci);
            _acik.Add(sunucu);
        }

        _ = PompalaAsync(istemci, sunucu);
        _ = PompalaAsync(sunucu, istemci);
    }

    private static async Task PompalaAsync(TcpClient kaynak, TcpClient hedef)
    {
        try
        {
            await kaynak.GetStream().CopyToAsync(hedef.GetStream());
            hedef.Client.Shutdown(SocketShutdown.Send);
        }
        catch (Exception)
        {
        }
    }

    private static void SertKapat(TcpClient soket)
    {
        try
        {
            soket.Client.LingerState = new LingerOption(true, 0);
            soket.Close();
        }
        catch (Exception)
        {
        }
    }

    private static TaskCompletionSource AcikKapi()
    {
        var kapi = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        kapi.SetResult();
        return kapi;
    }
}
