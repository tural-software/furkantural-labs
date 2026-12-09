using Xunit;

namespace Lab_41_LogContractTests;

public sealed class SiparisKaydiTestleri
{
    [Fact]
    public void Siparis_alininca_bir_Information_kaydi_yazilir()
        => KayitDenetimleri.KayitYazildi(TestOrtami.SiparisAl());

    [Fact]
    public void Siparis_kaydi_telemetri_sozlesmesine_uyar()
        => KayitDenetimleri.SozlesmeyeUyuyor(TestOrtami.SiparisAl());
}
