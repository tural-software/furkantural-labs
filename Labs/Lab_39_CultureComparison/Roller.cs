using System.Globalization;

namespace Lab_39_CultureComparison;

public static class Roller
{
    public static readonly string[] Girdiler =
        ["Admin", "Editor", "Author", "Viewer", "Moderator", "Billing", "Support", "Auditor", "Owner", "Guest"];

    public static readonly string[] Kanonik =
        ["ADMIN", "EDITOR", "AUTHOR", "VIEWER", "MODERATOR", "BILLING", "SUPPORT", "AUDITOR", "OWNER", "GUEST"];

    public static readonly HashSet<string> KanonikKume = new(Kanonik, StringComparer.Ordinal);

    public static int Say(Func<string, bool> taniniyor)
    {
        var taninan = 0;

        foreach (var rol in Girdiler)
        {
            if (taniniyor(rol))
                taninan++;
            else if (!rol.Contains('i'))
                throw new InvalidOperationException(
                    $"'i' taşımayan {rol} tanınmadı; karşılaştırma başka bir yerden bozuluyor, senaryo kurulmadı.");
        }

        return taninan;
    }
}

public sealed class KulturKapsami : IDisposable
{
    private readonly CultureInfo _onceki = CultureInfo.CurrentCulture;

    public KulturKapsami(string ad) => Gec(ad);

    public void Gec(string ad)
    {
        CultureInfo.CurrentCulture = new CultureInfo(ad);

        if (CultureInfo.CurrentCulture.Name != ad)
            throw new InvalidOperationException(
                $"Kültür {CultureInfo.CurrentCulture.Name} oldu, {ad} bekleniyordu; senaryo kurulmadı.");
    }

    public void Dispose() => CultureInfo.CurrentCulture = _onceki;
}
