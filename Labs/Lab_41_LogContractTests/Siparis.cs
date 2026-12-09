using Microsoft.Extensions.Compliance.Classification;

namespace Lab_41_LogContractTests;

public sealed record Siparis(int Id, decimal Tutar, int Adet);

public static class Siniflandirma
{
    public static DataClassification KisiselVeri { get; } = new("Lab41", nameof(KisiselVeri));
}

public sealed class KisiselVeriAttribute() : DataClassificationAttribute(Siniflandirma.KisiselVeri);
