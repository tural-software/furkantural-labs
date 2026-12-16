using System.Net.Sockets;
using System.Text;

namespace Lab_60_CapturedHttpContext;

public sealed class HamBaglanti : IDisposable
{
    private static readonly TimeSpan Sinir = TimeSpan.FromSeconds(10);

    private readonly TcpClient _tcp;
    private readonly NetworkStream _akis;
    private readonly string _sunucu;

    private HamBaglanti(TcpClient tcp, string sunucu)
    {
        _tcp = tcp;
        _akis = tcp.GetStream();
        _sunucu = sunucu;
    }

    public static async Task<HamBaglanti> AcAsync(Uri adres)
    {
        var tcp = new TcpClient { NoDelay = true };
        await tcp.ConnectAsync(adres.Host, adres.Port);
        return new HamBaglanti(tcp, adres.Authority);
    }

    public async Task<int> GonderAsync(string yol, string kullanici, string kullaniciBasligi, bool kapat)
    {
        var istek = new StringBuilder()
            .Append($"POST {yol} HTTP/1.1\r\n")
            .Append($"Host: {_sunucu}\r\n")
            .Append($"{kullaniciBasligi}: {kullanici}\r\n")
            .Append("Content-Length: 0\r\n")
            .Append(kapat ? "Connection: close\r\n" : string.Empty)
            .Append("\r\n")
            .ToString();

        using var sinir = new CancellationTokenSource(Sinir);
        await _akis.WriteAsync(Encoding.ASCII.GetBytes(istek), sinir.Token);
        return await YanitOkuAsync(sinir.Token);
    }

    public async Task KapanmasiniBekleAsync()
    {
        using var sinir = new CancellationTokenSource(Sinir);
        var tampon = new byte[1];
        var okunan = await _akis.ReadAsync(tampon, sinir.Token);

        if (okunan != 0)
            throw new InvalidOperationException("Sunucu yanıttan sonra bağlantıyı kapatmadı, bayt göndermeye devam etti.");
    }

    private async Task<int> YanitOkuAsync(CancellationToken ct)
    {
        var baslik = new StringBuilder();
        var tampon = new byte[1];

        while (!baslik.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal))
        {
            if (await _akis.ReadAsync(tampon, ct) == 0)
                throw new InvalidOperationException("Sunucu yanıtı bitirmeden bağlantıyı kapattı.");

            baslik.Append((char)tampon[0]);
        }

        var satirlar = baslik.ToString().Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        var durum = int.Parse(satirlar[0].Split(' ')[1]);
        var uzunluk = 0;

        foreach (var satir in satirlar.Skip(1))
        {
            var ayrac = satir.IndexOf(':');
            var ad = satir[..ayrac].Trim();
            var deger = satir[(ayrac + 1)..].Trim();

            if (ad.Equals("Transfer-Encoding", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Yanıt parçalı geldi; bu istemci yalnızca Content-Length okur.");

            if (ad.Equals("Content-Length", StringComparison.OrdinalIgnoreCase))
                uzunluk = int.Parse(deger);
        }

        var govde = new byte[uzunluk];
        await _akis.ReadExactlyAsync(govde, ct);

        return durum;
    }

    public void Dispose()
    {
        _akis.Dispose();
        _tcp.Dispose();
    }
}
