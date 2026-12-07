using Microsoft.Extensions.Compliance.Classification;

namespace Lab_40_TelemetryFields;

public sealed record Siparis(int Id, decimal Tutar, int Adet);

public static class Ornek
{
    public static Siparis Siparis { get; } = new(1001, 249.90m, 3);

    public const string Eposta = "ayse@example.com";
}

public static class Siniflandirma
{
    public static DataClassification KisiselVeri { get; } = new("Lab40", nameof(KisiselVeri));
}

public sealed class KisiselVeriAttribute() : DataClassificationAttribute(Siniflandirma.KisiselVeri);
