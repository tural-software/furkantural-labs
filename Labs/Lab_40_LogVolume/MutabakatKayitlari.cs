using Microsoft.Extensions.Logging;

namespace Lab_40_LogVolume;

public static partial class MutabakatKayitlari
{
    public const string Kategori = "Lab_40.Mutabakat";

    [LoggerMessage(LogLevel.Debug, "İş {IsNo}: kayıt {KayitNo} okundu")]
    public static partial void KayitOkundu(this ILogger logger, int isNo, int kayitNo);

    [LoggerMessage(LogLevel.Debug, "İş {IsNo}: kayıt {KayitNo} doğrulandı")]
    public static partial void KayitDogrulandi(this ILogger logger, int isNo, int kayitNo);

    [LoggerMessage(LogLevel.Debug, "İş {IsNo}: kayıt {KayitNo} bankayla eşleştirildi")]
    public static partial void KayitEslestirildi(this ILogger logger, int isNo, int kayitNo);

    [LoggerMessage(LogLevel.Error, "İş {IsNo}: kayıt {KayitNo} işlenemedi")]
    public static partial void KayitIslenemedi(this ILogger logger, int isNo, int kayitNo);

    [LoggerMessage(LogLevel.Information, "İş {IsNo} bitti: {KayitSayisi} kayıt")]
    public static partial void IsBitti(this ILogger logger, int isNo, int kayitSayisi);
}
