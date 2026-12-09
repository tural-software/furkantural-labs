using System.Diagnostics;
using System.Threading.Channels;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Lab_41_BatchTracing;

public enum YayinModu { BaglamYok, IlkEbeveyn, Baglantilar, OgeBasinaAlt, Satirdan }

public sealed record GonderimIsi(int SiparisNo, ActivityContext Baglam, string? IzUstBilgisi);

public sealed class GonderimKuyrugu(YayinModu mod)
{
    public YayinModu Mod { get; } = mod;

    public Channel<GonderimIsi> Isler { get; } = Channel.CreateUnbounded<GonderimIsi>();

    public TaskCompletionSource Bitti { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
}

public sealed class TopluYayinci(GonderimKuyrugu kuyruk, ILoggerFactory fabrika) : BackgroundService
{
    public const int PartiBoyutu = 5;

    public const string GonderimAdi = "Toplu gönderim";

    public static readonly ActivitySource Kaynak = new("Lab_41.Yayinci");

    private readonly ILogger _logger = fabrika.CreateLogger(YayinKayitlari.Kategori);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var parti = new List<GonderimIsi>(PartiBoyutu);

        await foreach (var gonderimIsi in kuyruk.Isler.Reader.ReadAllAsync(stoppingToken))
        {
            parti.Add(gonderimIsi);
            if (parti.Count < PartiBoyutu)
                continue;

            Yayimla(parti);
            parti.Clear();
        }

        kuyruk.Bitti.TrySetResult();
    }

    private void Yayimla(List<GonderimIsi> parti)
    {
        var baglamlar = parti.Select(Baglam).ToList();

        using var gonderim = kuyruk.Mod switch
        {
            YayinModu.BaglamYok => Kaynak.StartActivity(GonderimAdi, ActivityKind.Producer),
            YayinModu.IlkEbeveyn => Kaynak.StartActivity(GonderimAdi, ActivityKind.Producer, baglamlar[0]),
            _ => Kaynak.StartActivity(
                GonderimAdi, ActivityKind.Producer, parentContext: default,
                links: baglamlar.Where(b => b != default).Select(b => new ActivityLink(b))),
        };

        if (kuyruk.Mod == YayinModu.OgeBasinaAlt)
        {
            for (var i = 0; i < parti.Count; i++)
            {
                using var oge = gonderim is null
                    ? null
                    : Kaynak.StartActivity(
                        "Sipariş gönderime eklendi", ActivityKind.Producer, baglamlar[i],
                        links: [new ActivityLink(gonderim.Context)]);
                _logger.SiparisGonderildi(parti[i].SiparisNo);
            }
        }

        _logger.TopluGonderildi(parti.Count);
    }

    private ActivityContext Baglam(GonderimIsi gonderimIsi) =>
        kuyruk.Mod == YayinModu.Satirdan
            ? ActivityContext.TryParse(gonderimIsi.IzUstBilgisi, null, out var satirdaki) ? satirdaki : default
            : gonderimIsi.Baglam;
}
