using Microsoft.Extensions.Logging;

namespace Lab_41_RequestBuffer;

public static partial class Kayitlar
{
    public const string SiparisKategorisi = "Lab_41.Siparis";

    public const string MutabakatKategorisi = "Lab_41.Mutabakat";

    [LoggerMessage(LogLevel.Debug, "Sipariş {SiparisNo} için {Adim}. stok adımı işlendi")]
    public static partial void AdimIslendi(this ILogger logger, int siparisNo, int adim);

    [LoggerMessage(LogLevel.Information, "Sipariş {SiparisNo} tamamlandı")]
    public static partial void SiparisTamamlandi(this ILogger logger, int siparisNo);

    [LoggerMessage(LogLevel.Error, "Sipariş {SiparisNo} işlenemedi")]
    public static partial void SiparisIslenemedi(this ILogger logger, int siparisNo);

    [LoggerMessage(LogLevel.Debug, "Mutabakatın {Adim}. adımı işlendi")]
    public static partial void MutabakatAdimi(this ILogger logger, int adim);
}
