namespace Lab_33_CacheStampede;

public sealed class Kaynak(string deger, int hataVerecekCagriSayisi = 0)
{
    private readonly TaskCompletionSource _kapi = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _cagri;

    public int Cagri => Volatile.Read(ref _cagri);

    public string Deger { get; } = deger;

    public async Task<string> GetirAsync(CancellationToken ct = default)
    {
        var sira = Interlocked.Increment(ref _cagri);

        await _kapi.Task.WaitAsync(ct);

        if (sira <= hataVerecekCagriSayisi)
            throw new KaynakHatasi(sira);

        return Deger;
    }

    public void KapiyiAc() => _kapi.TrySetResult();
}

public sealed class KaynakHatasi(int sira) : Exception($"Kaynak {sira}. çağrıda hata verdi.");
