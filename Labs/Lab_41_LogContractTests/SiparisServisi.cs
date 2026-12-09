using Microsoft.Extensions.Logging;

namespace Lab_41_LogContractTests;

public enum Bozulma { Yok, EtiketAdi, Siniflandirma, NesneAcilmadi, Seviye, OlayAdi, RedaksiyonKaydi }

public sealed class SiparisServisi(ILogger<SiparisServisi> logger, Bozulma bozulma = Bozulma.Yok)
{
    public void SiparisAl(Siparis siparis, string eposta)
    {
        switch (bozulma)
        {
            case Bozulma.EtiketAdi:
                EtiketAdiUnutuldu.SiparisAlindi(logger, siparis, eposta);
                break;
            case Bozulma.Siniflandirma:
                SiniflandirmaUnutuldu.SiparisAlindi(logger, siparis, eposta);
                break;
            case Bozulma.NesneAcilmadi:
                NesneAcilmadi.SiparisAlindi(logger, siparis, eposta);
                break;
            case Bozulma.Seviye:
                SeviyeDustu.SiparisAlindi(logger, siparis, eposta);
                break;
            case Bozulma.OlayAdi:
                OlayAdiDegisti.SiparisKaydedildi(logger, siparis, eposta);
                break;
            default:
                logger.SiparisAlindi(siparis, eposta);
                break;
        }
    }
}
