using System.Collections.Concurrent;
using System.Diagnostics;
using System.Threading.Channels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.Buffering;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Lab_40_LogVolume;

public sealed record MutabakatIsi(int No, int? BozukKayit, ActivityContext IzBaglami);

public sealed class IsKuyrugu
{
    public IsKuyrugu(IReadOnlyList<MutabakatIsi> isler)
    {
        foreach (var mutabakat in isler)
            Isler.Writer.TryWrite(mutabakat);

        Isler.Writer.Complete();
    }

    public Channel<MutabakatIsi> Isler { get; } = Channel.CreateUnbounded<MutabakatIsi>();

    public TaskCompletionSource Bitti { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public ConcurrentQueue<bool?> Kararlar { get; } = new();
}

public sealed class MutabakatIscisi(IsKuyrugu kuyruk, ILoggerFactory fabrika, IServiceProvider servisler) : BackgroundService
{
    public const int KayitSayisi = 10;

    public static readonly ActivitySource Kaynak = new("Lab_40.Mutabakat");

    private readonly ILogger _logger = fabrika.CreateLogger(MutabakatKayitlari.Kategori);

    private readonly GlobalLogBuffer? _tampon = servisler.GetService<GlobalLogBuffer>();

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var mutabakat in kuyruk.Isler.Reader.ReadAllAsync(stoppingToken))
        {
            using var etkinlik = Kaynak.StartActivity("Mutabakat", ActivityKind.Consumer, mutabakat.IzBaglami);
            kuyruk.Kararlar.Enqueue(etkinlik?.Recorded);

            for (var kayit = 1; kayit <= KayitSayisi; kayit++)
            {
                _logger.KayitOkundu(mutabakat.No, kayit);
                _logger.KayitDogrulandi(mutabakat.No, kayit);
                _logger.KayitEslestirildi(mutabakat.No, kayit);

                if (kayit == mutabakat.BozukKayit)
                {
                    _logger.KayitIslenemedi(mutabakat.No, kayit);
                    _tampon?.Flush();
                }
            }

            _logger.IsBitti(mutabakat.No, KayitSayisi);
        }

        kuyruk.Bitti.TrySetResult();
    }
}
