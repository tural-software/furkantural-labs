using FurkanTural_Labs_Application.Diagnostics;
using Microsoft.Extensions.Logging.Testing;
using Xunit;
using Xunit.Sdk;

namespace Lab_41_LogContractTests;

public sealed class KanitTablosu
{
    private static readonly Bozulma[] Bozulmalar = [.. Enum.GetValues<Bozulma>().Where(b => b != Bozulma.Yok)];

    [Fact]
    public async Task Kanit_tutar()
    {
        var report = new LabReport(
            title: "Lab_41 — Log sözleşmesi testi: FakeLogCollector ile kaç bozulma yakalanıyor",
            claim: $"Bir servis siparişi [LoggerMessage] ile kaydediyor; testler kaydı FakeLogCollector'dan okuyor. Saf test " +
                   "'Information seviyesinde bir kayıt yazıldı mı' diye, sözleşme testi olay adı, seviye, üç sipariş alanı, " +
                   $"e-postanın HMAC belirteci ve e-postanın hiçbir alanda ham geçmemesi üzerinden bakıyor. İkisi de doğru " +
                   $"kayda ve {Bozulmalar.Length} bozuk sürüme karşı koşuyor. Ölçülen, kırmızıya dönen koşu sayısı.",
            metric: "Kırmızı koşu");

        await report.MeasureAsync(
            "1) Saf test, doğru kayıt",
            Expectation.Exactly(0),
            () => Task.FromResult(Kirmizi(KayitDenetimleri.KayitYazildi, Bozulma.Yok)));

        await report.MeasureAsync(
            $"2) Saf test, {Bozulmalar.Length} bozulma",
            Expectation.Exactly(1),
            () => Task.FromResult(Bozulmalar.Sum(b => Kirmizi(KayitDenetimleri.KayitYazildi, b))),
            note: $"Kırmızıya dönen: {Liste(Bozulmalar.Where(b => Kirmizi(KayitDenetimleri.KayitYazildi, b) == 1))}. " +
                  $"Yeşil geçen: {Liste(Bozulmalar.Where(b => Kirmizi(KayitDenetimleri.KayitYazildi, b) == 0))}.");

        await report.MeasureAsync(
            "3) Sözleşme testi, doğru kayıt",
            Expectation.Exactly(0),
            () => Task.FromResult(Kirmizi(KayitDenetimleri.SozlesmeyeUyuyor, Bozulma.Yok)));

        await report.MeasureAsync(
            $"4) Sözleşme testi, {Bozulmalar.Length} bozulma",
            Expectation.Exactly(Bozulmalar.Length),
            () => Task.FromResult(Bozulmalar.Sum(b => Kirmizi(KayitDenetimleri.SozlesmeyeUyuyor, b))),
            note: string.Join(" ", Bozulmalar.Select(b => $"{b} → {IlkHata(KayitDenetimleri.SozlesmeyeUyuyor, b)}.")));

        Assert.Equal(0, report.Print());
    }

    private static int Kirmizi(Action<IReadOnlyList<FakeLogRecord>> test, Bozulma bozulma)
        => IlkHata(test, bozulma) is null ? 0 : 1;

    private static string? IlkHata(Action<IReadOnlyList<FakeLogRecord>> test, Bozulma bozulma)
    {
        try
        {
            test(TestOrtami.SiparisAl(bozulma));
            return null;
        }
        catch (XunitException hata)
        {
            var satirlar = hata.Message.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            var ayrinti = satirlar.Where(s => s.StartsWith("Expected:", StringComparison.Ordinal)
                                              || s.StartsWith("Actual:", StringComparison.Ordinal)).ToList();
            return ayrinti.Count > 0 ? string.Join(", ", ayrinti) : satirlar[0];
        }
    }

    private static string Liste(IEnumerable<Bozulma> bozulmalar)
    {
        var adlar = bozulmalar.Select(b => b.ToString()).ToList();
        return adlar.Count == 0 ? "yok" : string.Join(", ", adlar);
    }
}
