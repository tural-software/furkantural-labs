using Microsoft.Extensions.Logging;

namespace Lab_40_LoggerMessageCost;

public static partial class SiparisKayitlari
{
    public const string Sablon = "Sipariş {SiparisId} için {Adet} ürün ayrıldı";

    public const string YediliSablon =
        "Sipariş {SiparisId} için {Adet} ürün {DepoId} deposunda {RafId} rafından {KoliId} kolisine " +
        "{PersonelId} numaralı personel tarafından {Dakika} dakikada toplandı";

    public static readonly Action<ILogger, int, int, Exception?> TanimliAyrildi =
        LoggerMessage.Define<int, int>(LogLevel.Debug, new EventId(1, nameof(TanimliAyrildi)), Sablon);

    [LoggerMessage(EventId = 2, Level = LogLevel.Debug, Message = Sablon)]
    public static partial void UrunAyrildiAyrinti(this ILogger logger, int siparisId, int adet);

    [LoggerMessage(EventId = 3, Level = LogLevel.Information, Message = Sablon)]
    public static partial void UrunAyrildi(this ILogger logger, int siparisId, int adet);

    [LoggerMessage(EventId = 4, Level = LogLevel.Information, Message = YediliSablon)]
    public static partial void SiparisToplandi(
        this ILogger logger, int siparisId, int adet, int depoId, int rafId, int koliId, int personelId, int dakika);
}
