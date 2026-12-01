namespace Lab_37_TransientDisposables;

public sealed class KaynakSayaci
{
    public int Olusturulan { get; private set; }

    public int Kapatilan { get; private set; }

    public void Olustu() => Olusturulan++;

    public void Kapandi() => Kapatilan++;
}

public sealed class Baglanti : IDisposable
{
    private readonly KaynakSayaci _sayac;
    private bool _kapali;

    public Baglanti(KaynakSayaci sayac)
    {
        _sayac = sayac;
        _sayac.Olustu();
    }

    public void Gonder() => ObjectDisposedException.ThrowIf(_kapali, this);

    public void Dispose()
    {
        _kapali = true;
        _sayac.Kapandi();
    }
}

public sealed class RaporUretici(Baglanti baglanti)
{
    public void Uret() => baglanti.Gonder();
}

public sealed class IsCalistirici(IServiceProvider saglayici)
{
    public void Calistir(int adet, Action<IServiceProvider> isi)
    {
        for (var i = 0; i < adet; i++)
            isi(saglayici);
    }
}
