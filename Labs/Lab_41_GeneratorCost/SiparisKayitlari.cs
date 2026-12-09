using Microsoft.Extensions.Logging;

namespace Lab_41_GeneratorCost;

public static partial class SiparisKayitlari
{
    public const string Kategori = "Lab_41.Siparis";

    public const string Sablon = "Sipariş {SiparisId} için {Adet} ürün ayrıldı";

    public const string EpostaEtiketi = "kullanici.eposta";

    public static readonly Action<ILogger, int, int, Exception?> TanimliAyrildi =
        LoggerMessage.Define<int, int>(LogLevel.Information, new EventId(1, nameof(TanimliAyrildi)), Sablon);

    [LoggerMessage(LogLevel.Debug, Sablon)]
    public static partial void UrunAyrildiAyrinti(this ILogger logger, int siparisId, int adet);

    [LoggerMessage(LogLevel.Information, Sablon)]
    public static partial void UrunAyrildi(this ILogger logger, int siparisId, int adet);

    [LoggerMessage(LogLevel.Information, "Müşteri {Kanal} kanalından {SablonAdi} şablonuyla bilgilendirildi")]
    public static partial void MusteriBilgilendirildi(this ILogger logger, string kanal, string sablonAdi);

    [LoggerMessage(LogLevel.Information, "Sipariş alındı")]
    public static partial void SiparisAlindi(this ILogger logger, [LogProperties] Siparis siparis);

    [LoggerMessage(LogLevel.Information, "Sipariş onayı gönderildi")]
    public static partial void OnayGonderildi(this ILogger logger, [TagName(EpostaEtiketi)] string eposta);

    [LoggerMessage(LogLevel.Information, "Sipariş onayı gönderildi")]
    public static partial void OnayGonderildiGizli(this ILogger logger, [TagName(EpostaEtiketi)][KisiselVeri] string eposta);
}
