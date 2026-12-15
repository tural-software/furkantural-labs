using System.Collections.Concurrent;
using System.Collections.Immutable;

namespace Lab_58_ImmutableEntries;

public enum Yazim
{
    OkuYaz,
    AddOrUpdate
}

public enum Silme
{
    Kosulsuz,
    Karsilastirarak
}

public sealed class Denemeler
{
    public static Denemeler Bos { get; } = new(ImmutableArray<DateTime>.Empty);

    private readonly ImmutableArray<DateTime> _anlar;

    private Denemeler(ImmutableArray<DateTime> anlar) => _anlar = anlar;

    public int Sayi => _anlar.Length;

    public Denemeler Pencerede(DateTime an) => new(_anlar.RemoveAll(t => an - t > DegismezSayac.Pencere));

    public Denemeler Ekle(DateTime an) => new(_anlar.Add(an));
}

public sealed class DegismezSayac(Yazim yazim, Silme silme, Kesit kesit)
{
    public static readonly TimeSpan Pencere = TimeSpan.FromMinutes(15);

    private readonly ConcurrentDictionary<string, Denemeler> _girdiler = new();
    private int _guncellemeCagrisi;

    public int GuncellemeCagrisi => Volatile.Read(ref _guncellemeCagrisi);

    public void Kaydet(string anahtar, DateTime an)
    {
        if (yazim == Yazim.AddOrUpdate)
        {
            _girdiler.AddOrUpdate(
                anahtar,
                _ =>
                {
                    kesit.GirdiAlindi();
                    return Denemeler.Bos.Ekle(an);
                },
                (_, okunan) =>
                {
                    Interlocked.Increment(ref _guncellemeCagrisi);
                    kesit.GirdiAlindi();
                    return okunan.Pencerede(an).Ekle(an);
                });

            return;
        }

        var mevcut = _girdiler.TryGetValue(anahtar, out var okunanDeger) ? okunanDeger : Denemeler.Bos;
        kesit.GirdiAlindi();
        _girdiler[anahtar] = mevcut.Pencerede(an).Ekle(an);
    }

    public int Supur(DateTime an)
    {
        var silinen = 0;

        foreach (var cift in _girdiler)
        {
            if (cift.Value.Pencerede(an).Sayi > 0)
                continue;

            kesit.KararVerildi();

            var silindi = silme == Silme.Karsilastirarak
                ? _girdiler.TryRemove(cift)
                : _girdiler.TryRemove(cift.Key, out _);

            if (silindi)
                silinen++;
        }

        return silinen;
    }

    public void Sifirla(string anahtar) => _girdiler.TryRemove(anahtar, out _);

    public int Say(string anahtar, DateTime an) =>
        _girdiler.TryGetValue(anahtar, out var denemeler) ? denemeler.Pencerede(an).Sayi : 0;
}
