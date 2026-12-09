using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Xunit;

namespace Lab_41_LogContractTests;

public static class KayitDenetimleri
{
    public static void KayitYazildi(IReadOnlyList<FakeLogRecord> kayitlar)
        => Assert.Single(kayitlar, k => k.Level == LogLevel.Information);

    public static void SozlesmeyeUyuyor(IReadOnlyList<FakeLogRecord> kayitlar)
    {
        var kayit = Assert.Single(kayitlar);

        Assert.Equal(LogLevel.Information, kayit.Level);
        Assert.Equal(nameof(SiparisKayitlari.SiparisAlindi), kayit.Id.Name);
        Assert.Equal("1001", kayit.GetStructuredStateValue("siparis.Id"));
        Assert.Equal("249.90", kayit.GetStructuredStateValue("siparis.Tutar"));
        Assert.Equal("3", kayit.GetStructuredStateValue("siparis.Adet"));
        Assert.Equal(TestOrtami.BeklenenBelirtec, kayit.GetStructuredStateValue(SiparisKayitlari.EpostaEtiketi));
        Assert.DoesNotContain(kayit.StructuredState ?? [], alan => alan.Value?.Contains(TestOrtami.Eposta) == true);
    }
}
