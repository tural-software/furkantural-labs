using Microsoft.Extensions.Logging;

namespace Lab_40_TelemetryFields;

public static partial class SiparisKayitlari
{
    public const string Kategori = "Lab_40.Siparis";

    public const string EpostaEtiketi = "kullanici.eposta";

    [LoggerMessage(LogLevel.Information, "Sipariş alındı")]
    public static partial void SiparisAlindi(
        this ILogger logger, [LogProperties] Siparis siparis, [TagName(EpostaEtiketi)][KisiselVeri] string eposta);

    [LoggerMessage(LogLevel.Information, "Sipariş işlendi")]
    public static partial void SiparisIslendi(
        this ILogger logger, [LogProperties] Siparis siparis, [TagName(EpostaEtiketi)][KisiselVeri] string eposta);
}
