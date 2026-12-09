using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Compliance.Classification;
using Microsoft.Extensions.Compliance.Redaction;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace Lab_41_LogContractTests;

public static class TestOrtami
{
    public const int AnahtarNo = 41;

    public const string Eposta = "ayse@example.com";

    public static Siparis Siparis { get; } = new(1001, 249.90m, 3);

    private static readonly byte[] Anahtar = [.. Enumerable.Range(1, 64).Select(i => (byte)i)];

    public static string BeklenenBelirtec { get; } =
        $"{AnahtarNo}:{Convert.ToBase64String(HMACSHA256.HashData(Anahtar, Encoding.Unicode.GetBytes($"{Eposta}:{SiparisKayitlari.EpostaEtiketi}"))[..16])}";

    public static IReadOnlyList<FakeLogRecord> SiparisAl(Bozulma bozulma = Bozulma.Yok)
    {
        var servisler = new ServiceCollection();
        servisler.AddLogging(g =>
        {
            g.AddFakeLogging();
            if (bozulma != Bozulma.RedaksiyonKaydi)
                g.EnableRedaction();
        });
        servisler.AddRedaction(r => r.SetHmacRedactor(
            o =>
            {
                o.Key = Convert.ToBase64String(Anahtar);
                o.KeyId = AnahtarNo;
            },
            new DataClassificationSet(Siniflandirma.KisiselVeri)));
        servisler.AddSingleton(s => new SiparisServisi(s.GetRequiredService<ILogger<SiparisServisi>>(), bozulma));

        using var saglayici = servisler.BuildServiceProvider();
        saglayici.GetRequiredService<SiparisServisi>().SiparisAl(Siparis, Eposta);

        return saglayici.GetFakeLogCollector().GetSnapshot();
    }
}
