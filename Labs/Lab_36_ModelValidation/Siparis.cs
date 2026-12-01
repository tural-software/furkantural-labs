using System.ComponentModel.DataAnnotations;

namespace Lab_36_ModelValidation;

public sealed class Adres
{
    [Required]
    public string? Sehir { get; set; }
}

public sealed class Kalem
{
    [Required]
    public string? Urun { get; set; }

    [Range(1, 100)]
    public int Adet { get; set; }
}

public sealed class SiparisIstegi : IValidatableObject
{
    [Required, StringLength(50)]
    public string? Musteri { get; set; }

    [Required, EmailAddress]
    public string? Eposta { get; set; }

    [Required]
    public Adres? Adres { get; set; }

    [MinLength(1)]
    public List<Kalem> Kalemler { get; set; } = [];

    public DateOnly SiparisTarihi { get; set; }

    public DateOnly TeslimTarihi { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (TeslimTarihi < SiparisTarihi)
            yield return new ValidationResult("Teslim tarihi sipariş tarihinden önce olamaz.", [nameof(TeslimTarihi)]);
    }
}

public sealed record SiparisKaydi(
    [Required, StringLength(50)] string? Musteri,
    [Required, EmailAddress] string? Eposta,
    [Required] Adres? Adres,
    [MinLength(1)] List<Kalem> Kalemler,
    DateOnly SiparisTarihi,
    DateOnly TeslimTarihi) : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (TeslimTarihi < SiparisTarihi)
            yield return new ValidationResult("Teslim tarihi sipariş tarihinden önce olamaz.", [nameof(TeslimTarihi)]);
    }
}
