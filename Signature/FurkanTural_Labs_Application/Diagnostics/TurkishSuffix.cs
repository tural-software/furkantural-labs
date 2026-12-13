namespace FurkanTural_Labs_Application.Diagnostics;

public static class TurkishSuffix
{
    private static readonly string[] OnesSuffixes = ["", "i", "si", "ü", "ü", "i", "sı", "si", "i", "u"];
    private static readonly string[] TensSuffixes = ["", "u", "si", "u", "ı", "si", "ı", "i", "i", "ı"];

    public static string Possessive(int count)
    {
        var n = Math.Abs((long)count);
        return n switch
        {
            0 => "ı",
            _ when n % 10 != 0 => OnesSuffixes[n % 10],
            _ when n % 100 != 0 => TensSuffixes[n / 10 % 10],
            _ when n % 1_000 != 0 => "ü",
            _ when n % 1_000_000 != 0 => "i",
            _ when n % 1_000_000_000 != 0 => "u",
            _ => "ı"
        };
    }
}
