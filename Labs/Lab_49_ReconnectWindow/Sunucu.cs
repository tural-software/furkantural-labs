using System.Collections.Concurrent;
using System.Threading.Channels;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Lab_49_ReconnectWindow;

public sealed class Sunucu : IAsyncDisposable
{
    private readonly WebApplication _app;

    private Sunucu(WebApplication app) => _app = app;

    public int Port { get; private set; }
    public IHubContext<SohbetHub> Hub => _app.Services.GetRequiredService<IHubContext<SohbetHub>>();

    public static async Task<Sunucu> BaslatAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Services.AddSignalR();
        builder.Services.AddSingleton<IUserIdProvider, SorgudanKullanici>();

        var app = builder.Build();
        app.MapHub<SohbetHub>("/sohbet");
        app.MapHub<SohbetHub>("/durumlu", o => o.AllowStatefulReconnects = true);
        await app.StartAsync();

        var adres = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        return new Sunucu(app) { Port = new Uri(adres).Port };
    }

    public async Task GonderAsync(string kullanici, int no, bool herkese = false)
    {
        Posta.Ekle(kullanici, no);
        if (herkese)
            await Hub.Clients.All.SendAsync("Mesaj", no);
        else
            await Hub.Clients.User(kullanici).SendAsync("Mesaj", no);
    }

    public ValueTask DisposeAsync() => _app.DisposeAsync();
}

public sealed class SorgudanKullanici : IUserIdProvider
{
    public string? GetUserId(HubConnectionContext connection)
        => connection.GetHttpContext()?.Request.Query["kullanici"];
}

public static class Posta
{
    private static readonly ConcurrentDictionary<string, ConcurrentDictionary<int, bool>> Kutular = new();

    public static void Ekle(string kullanici, int no) => Kutu(kullanici)[no] = false;
    public static void Okundu(string kullanici, int no) => Kutu(kullanici)[no] = true;
    public static int[] Okunmamis(string kullanici) => Kutu(kullanici).Where(m => !m.Value).Select(m => m.Key).Order().ToArray();
    public static int[] Sonrakiler(string kullanici, int sonNo) => Kutu(kullanici).Keys.Where(no => no > sonNo).Order().ToArray();

    private static ConcurrentDictionary<int, bool> Kutu(string kullanici) => Kutular.GetOrAdd(kullanici, _ => new());
}

public static class HubOlaylari
{
    private static readonly ConcurrentDictionary<string, Channel<string>> Kanallar = new();

    public static void Yaz(string? kullanici, string olay)
    {
        if (kullanici is not null)
            Kanal(kullanici).Writer.TryWrite(olay);
    }

    public static async Task BekleAsync(string kullanici, string olay)
    {
        using var zaman = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        while (await Kanal(kullanici).Reader.ReadAsync(zaman.Token) != olay)
        {
        }
    }

    private static Channel<string> Kanal(string kullanici) => Kanallar.GetOrAdd(kullanici, _ => Channel.CreateUnbounded<string>());
}

public sealed class SohbetHub : Hub
{
    public override async Task OnConnectedAsync()
    {
        var kullanici = Context.UserIdentifier!;
        if (Context.GetHttpContext()?.Request.Query["okunmamis"].ToString() == "1")
            foreach (var no in Posta.Okunmamis(kullanici))
                await Clients.Caller.SendAsync("Mesaj", no);

        HubOlaylari.Yaz(kullanici, "baglandi");
    }

    public override Task OnDisconnectedAsync(Exception? exception)
    {
        HubOlaylari.Yaz(Context.UserIdentifier, "koptu");
        return Task.CompletedTask;
    }

    public void Okundu(int no) => Posta.Okundu(Context.UserIdentifier!, no);

    public int[] Kacirilanlar(int sonNo) => Posta.Sonrakiler(Context.UserIdentifier!, sonNo);
}
