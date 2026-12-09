using Microsoft.Extensions.Logging;

namespace Lab_41_LogContractTests;

public static partial class SiparisKayitlari
{
    public const string EpostaEtiketi = "kullanici.eposta";

    [LoggerMessage(LogLevel.Information, "Sipariş alındı")]
    public static partial void SiparisAlindi(
        this ILogger logger, [LogProperties] Siparis siparis, [TagName(EpostaEtiketi)][KisiselVeri] string eposta);
}

public static partial class EtiketAdiUnutuldu
{
    [LoggerMessage(LogLevel.Information, "Sipariş alındı")]
    public static partial void SiparisAlindi(ILogger logger, [LogProperties] Siparis siparis, [KisiselVeri] string eposta);
}

public static partial class SiniflandirmaUnutuldu
{
    [LoggerMessage(LogLevel.Information, "Sipariş alındı")]
    public static partial void SiparisAlindi(
        ILogger logger, [LogProperties] Siparis siparis, [TagName(SiparisKayitlari.EpostaEtiketi)] string eposta);
}

public static partial class NesneAcilmadi
{
    [LoggerMessage(LogLevel.Information, "Sipariş alındı")]
    public static partial void SiparisAlindi(
        ILogger logger, Siparis siparis, [TagName(SiparisKayitlari.EpostaEtiketi)][KisiselVeri] string eposta);
}

public static partial class SeviyeDustu
{
    [LoggerMessage(LogLevel.Debug, "Sipariş alındı")]
    public static partial void SiparisAlindi(
        ILogger logger, [LogProperties] Siparis siparis, [TagName(SiparisKayitlari.EpostaEtiketi)][KisiselVeri] string eposta);
}

public static partial class OlayAdiDegisti
{
    [LoggerMessage(LogLevel.Information, "Sipariş alındı")]
    public static partial void SiparisKaydedildi(
        ILogger logger, [LogProperties] Siparis siparis, [TagName(SiparisKayitlari.EpostaEtiketi)][KisiselVeri] string eposta);
}
