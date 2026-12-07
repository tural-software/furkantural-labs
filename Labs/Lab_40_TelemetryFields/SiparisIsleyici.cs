using System.Diagnostics;
using System.Threading.Channels;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Lab_40_TelemetryFields;

public sealed record IsEmri(Siparis Siparis, string Eposta, ActivityContext IzBaglami);

public sealed class SiparisKuyrugu
{
    public Channel<IsEmri> Emirler { get; } = Channel.CreateUnbounded<IsEmri>();

    public Channel<int> Islenenler { get; } = Channel.CreateUnbounded<int>();
}

public sealed class SiparisIsleyici(SiparisKuyrugu kuyruk, ILoggerFactory fabrika) : BackgroundService
{
    public static readonly ActivitySource Kaynak = new("Lab_40.Kuyruk");

    private readonly ILogger _logger = fabrika.CreateLogger(SiparisKayitlari.Kategori);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var emir in kuyruk.Emirler.Reader.ReadAllAsync(stoppingToken))
        {
            using (var etkinlik = emir.IzBaglami == default
                       ? null
                       : Kaynak.StartActivity("Sipariş işleniyor", ActivityKind.Consumer, emir.IzBaglami))
            {
                _logger.SiparisIslendi(emir.Siparis, emir.Eposta);
            }

            await kuyruk.Islenenler.Writer.WriteAsync(emir.Siparis.Id, stoppingToken);
        }
    }
}
