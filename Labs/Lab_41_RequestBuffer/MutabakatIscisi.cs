using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Lab_41_RequestBuffer;

public sealed class MutabakatIscisi(Koreografi koreografi, ILoggerFactory fabrika) : BackgroundService
{
    public const int AdimSayisi = 5;

    private readonly ILogger _logger = fabrika.CreateLogger(Kayitlar.MutabakatKategorisi);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await koreografi.IsciBasla.Task.WaitAsync(stoppingToken);

        for (var adim = 1; adim <= AdimSayisi; adim++)
            _logger.MutabakatAdimi(adim);

        koreografi.IsciYazdi.TrySetResult();
    }
}
