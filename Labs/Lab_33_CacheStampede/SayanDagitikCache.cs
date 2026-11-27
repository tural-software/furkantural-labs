using Microsoft.Extensions.Caching.Distributed;

namespace Lab_33_CacheStampede;

public sealed class SayanDagitikCache(IDistributedCache ic) : IDistributedCache
{
    private int _okuma;

    public int Okuma => Volatile.Read(ref _okuma);

    public bool Icerir(string key) => ic.Get(key) is not null;

    public byte[]? Get(string key)
    {
        Interlocked.Increment(ref _okuma);
        return ic.Get(key);
    }

    public Task<byte[]?> GetAsync(string key, CancellationToken token = default)
    {
        Interlocked.Increment(ref _okuma);
        return ic.GetAsync(key, token);
    }

    public void Set(string key, byte[] value, DistributedCacheEntryOptions options)
        => ic.Set(key, value, options);

    public Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options, CancellationToken token = default)
        => ic.SetAsync(key, value, options, token);

    public void Refresh(string key) => ic.Refresh(key);

    public Task RefreshAsync(string key, CancellationToken token = default) => ic.RefreshAsync(key, token);

    public void Remove(string key) => ic.Remove(key);

    public Task RemoveAsync(string key, CancellationToken token = default) => ic.RemoveAsync(key, token);
}
