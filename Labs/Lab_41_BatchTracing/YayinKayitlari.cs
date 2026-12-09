using Microsoft.Extensions.Logging;

namespace Lab_41_BatchTracing;

public static partial class YayinKayitlari
{
    public const string Kategori = "Lab_41.Yayinci";

    [LoggerMessage(LogLevel.Information, "{Adet} sipariş tek gönderimde yayımlandı")]
    public static partial void TopluGonderildi(this ILogger logger, int adet);

    [LoggerMessage(LogLevel.Information, "Sipariş {SiparisNo} gönderime eklendi")]
    public static partial void SiparisGonderildi(this ILogger logger, int siparisNo);
}
