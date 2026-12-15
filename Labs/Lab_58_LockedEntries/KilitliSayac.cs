using System.Collections.Concurrent;

namespace Lab_58_LockedEntries;

public sealed record Yama(bool YenidenBak, bool KilitAltindaSil, bool KarsilastirarakSil)
{
    public static Yama IlkHal { get; } = new(false, false, false);
    public static Yama YenidenBakma { get; } = new(true, false, false);
    public static Yama KilitAltindaSilme { get; } = new(false, true, false);
    public static Yama KilitVeYenidenBakma { get; } = new(true, true, false);
    public static Yama YenidenBakmaVeKarsilastirma { get; } = new(true, false, true);
    public static Yama UcuBirden { get; } = new(true, true, true);
}

public sealed class Girdi
{
    public Queue<DateTime> Anlar { get; } = new();

    public void Temizle(DateTime an)
    {
        while (Anlar.Count > 0 && an - Anlar.Peek() > KilitliSayac.Pencere)
            Anlar.Dequeue();
    }
}

public sealed class KilitliSayac(Yama yama, Kesit kesit)
{
    public static readonly TimeSpan Pencere = TimeSpan.FromMinutes(15);

    private readonly ConcurrentDictionary<string, Girdi> _girdiler = new();

    public void Kaydet(string anahtar, DateTime an)
    {
        while (true)
        {
            var girdi = _girdiler.GetOrAdd(anahtar, _ => new Girdi());
            kesit.GirdiAlindi();

            lock (girdi)
            {
                if (yama.YenidenBak && (!_girdiler.TryGetValue(anahtar, out var guncel) || !ReferenceEquals(guncel, girdi)))
                    continue;

                girdi.Temizle(an);
                girdi.Anlar.Enqueue(an);
                return;
            }
        }
    }

    public int Supur(DateTime an)
    {
        var silinen = 0;

        foreach (var cift in _girdiler)
        {
            if (yama.KilitAltindaSil)
            {
                lock (cift.Value)
                {
                    if (Bayat(cift.Value, an))
                    {
                        kesit.KararVerildi();
                        silinen += Sil(cift);
                    }
                }

                continue;
            }

            bool bayat;
            lock (cift.Value)
                bayat = Bayat(cift.Value, an);

            if (bayat)
            {
                kesit.KararVerildi();
                silinen += Sil(cift);
            }
        }

        return silinen;
    }

    public void Sifirla(string anahtar) => _girdiler.TryRemove(anahtar, out _);

    public int Say(string anahtar, DateTime an)
    {
        if (!_girdiler.TryGetValue(anahtar, out var girdi))
            return 0;

        lock (girdi)
        {
            girdi.Temizle(an);
            return girdi.Anlar.Count;
        }
    }

    private static bool Bayat(Girdi girdi, DateTime an)
    {
        girdi.Temizle(an);
        return girdi.Anlar.Count == 0;
    }

    private int Sil(KeyValuePair<string, Girdi> cift)
    {
        var silindi = yama.KarsilastirarakSil
            ? _girdiler.TryRemove(cift)
            : _girdiler.TryRemove(cift.Key, out _);

        return silindi ? 1 : 0;
    }
}
