using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;

namespace Lab_50_OptionsValidation;

public sealed class ApiAyarlari
{
    [Required, Url]
    public string TabanAdres { get; set; } = "";

    [Range(1, 60)]
    public int ZamanAsimiSaniye { get; set; } = 10;

    public YenidenDenemeAyarlari YenidenDeneme { get; set; } = new();
}

public sealed class DerinApiAyarlari
{
    [Required, Url]
    public string TabanAdres { get; set; } = "";

    [Range(1, 60)]
    public int ZamanAsimiSaniye { get; set; } = 10;

    [ValidateObjectMembers]
    public YenidenDenemeAyarlari YenidenDeneme { get; set; } = new();
}

public sealed class YenidenDenemeAyarlari
{
    [Range(0, 5)]
    public int Adet { get; set; } = 2;
}

[OptionsValidator]
public sealed partial class DerinApiAyarlariDogrulayici : IValidateOptions<DerinApiAyarlari>;

public sealed record SabitAdres(string Deger);
