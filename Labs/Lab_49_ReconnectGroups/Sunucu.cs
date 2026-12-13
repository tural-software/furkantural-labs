using System.Collections.Concurrent;
using System.Threading.Channels;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Lab_49_ReconnectGroups;

public sealed class Sunucu : IAsyncDisposable
{
    private readonly WebApplication _app;

    private Sunucu(WebApplication app) => _app = app;

    public int Port { get; private set; }
    public IHubContext<OdaHub> Hub => _app.Services.GetRequiredService<IHubContext<OdaHub>>();

    public static async Task<Sunucu> BaslatAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Services.AddSignalR();
        builder.Services.AddSingleton<IUserIdProvider, SorgudanKullanici>();

        var app = builder.Build();
        app.MapHub<OdaHub>("/oda");
        app.MapHub<OdaHub>("/durumlu", o => o.AllowStatefulReconnects = true);
        await app.StartAsync();

        var adres = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        return new Sunucu(app) { Port = new Uri(adres).Port };
    }

    public ValueTask DisposeAsync() => _app.DisposeAsync();
}

public sealed class SorgudanKullanici : IUserIdProvider
{
    public string? GetUserId(HubConnectionContext connection)
        => connection.GetHttpContext()?.Request.Query["kullanici"];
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

public sealed class OdaHub : Hub
{
    public override async Task OnConnectedAsync()
    {
        var grup = Context.GetHttpContext()?.Request.Query["grup"].ToString();
        if (!string.IsNullOrEmpty(grup))
            await Groups.AddToGroupAsync(Context.ConnectionId, grup);

        HubOlaylari.Yaz(Context.UserIdentifier, "baglandi");
    }

    public override Task OnDisconnectedAsync(Exception? exception)
    {
        HubOlaylari.Yaz(Context.UserIdentifier, "koptu");
        return Task.CompletedTask;
    }

    public Task GrubaKatil(string grup) => Groups.AddToGroupAsync(Context.ConnectionId, grup);
}
