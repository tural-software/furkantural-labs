namespace Lab_35_DbContextPooling;

public sealed class IstekBaglami
{
    private static readonly AsyncLocal<string?> _kiraci = new();

    public string? Kiraci
    {
        get => _kiraci.Value;
        set => _kiraci.Value = value;
    }
}
