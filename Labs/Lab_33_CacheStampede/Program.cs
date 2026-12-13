using System.Diagnostics;
using FurkanTural_Labs_Application.Diagnostics;
using Lab_33_CacheStampede;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

const int IstekSayisi = 100;
const string Anahtar = "urun:42";

var report = new LabReport(
    title: "Lab_33 — Cache stampede: soğuk bir anahtara aynı anda gelen istekler kaynağa kaç kez gidiyor",
    claim: "Her senaryoda pahalı bir kaynağın önünde bir cache duruyor ve istekler kaynak henüz " +
           "cevap vermemişken geliyor. Değişen şey cache'in türü, anahtar sayısı, kaynağın ya da " +
           "isteklerden birinin başına gelen; ölçülen şey kaynağın kaç kez çağrıldığı.",
    metric: "Kaynak çağrısı");

await report.MeasureAsync(
    "1) IMemoryCache.GetOrCreateAsync, 100 istek aynı anda",
    Expectation.Exactly(100),
    BellekEsZamanliAsync,
    note: "Kaynak cevap vermeden gelen her istek girdiyi boş buldu ve kaynağı kendisi çağırdı. " +
          "GetOrCreateAsync bir kilit değil: okur, bulamazsa üretir, sonra yazar. Aradaki pencerede " +
          "gelen herkes aynı işi baştan yapıyor.");

await report.MeasureAsync(
    "2) IMemoryCache.GetOrCreateAsync, aynı 100 istek sırayla",
    Expectation.Exactly(1),
    BellekSiraliAsync,
    note: "Aynı cache, aynı anahtar, aynı 100 istek; tek fark her isteğin bir öncekinin bitmesini " +
          "beklemesi. Kaynak bir kez çağrıldı. 1. senaryodaki 100'ü cache'in kendisi değil, " +
          "isteklerin kaynak meşgulken üst üste binmesi üretiyor.");

await report.MeasureAsync(
    "3) HybridCache.GetOrCreateAsync, 100 istek aynı anda",
    Expectation.Exactly(1),
    HibritEsZamanliAsync,
    note: "1. senaryonun birebir aynısı, tek fark cache'in türü. İlk istek kaynağı çağırdı, " +
          "sonraki 99'u aynı anahtar için süren işe katıldı ve aynı sonucu aldı.");

await report.MeasureAsync(
    "4) HybridCache, 10 anahtar × 10 istek aynı anda",
    Expectation.Exactly(10),
    HibritOnAnahtarAsync,
    note: "Birleştirme anahtar başına: her anahtar için bir çağrı, toplam 10. Onu da kaynağın " +
          "kapısı açılmadan başlamıştı, yani farklı anahtarlar birbirini beklemedi; tüm cache'i " +
          "tek kilide bağlamaktan farkı bu.");

await report.MeasureAsync(
    "5) HybridCache, kaynak hata veriyor, ardından tek istek",
    Expectation.Exactly(2),
    HibritHataAsync,
    note: "İlk çağrı patladı ve bekleyen 100 isteğin 100'ü aynı hatayı aldı: hata da sonuç gibi " +
          "paylaşılıyor. Ama saklanmıyor; arkadan gelen tek istek kaynağı yeniden çağırdı ve " +
          "değeri aldı. Toplam 2.");

await report.MeasureAsync(
    "6) HybridCache, kaynak hatayı yutup null döndürüyor, ardından tek istek",
    Expectation.Exactly(1),
    HibritYutulanHataAsync,
    note: "5. senaryonun aynısı, tek fark fabrikanın hatayı yakalayıp null döndürmesi. HybridCache " +
          "için bu başarılı bir sonuç: 100 isteğin 100'ü null aldı, null saklandı ve arkadan gelen " +
          "istek kaynağa hiç gitmeden yine null aldı. Geçici hata, girdinin ömrü boyunca cevap oldu.");

await report.MeasureAsync(
    "7) HybridCache, işi başlatan ilk istek iptal ediliyor",
    Expectation.Exactly(1),
    HibritIptalAsync,
    note: "İşi başlatan istek iptal edildi ve yalnızca kendisi OperationCanceledException aldı. " +
          "Kaynağa giden iş durmadı, yeniden de başlamadı; bekleyen 99 istek değeri aldı. Paylaşılan " +
          "işin jetonu ancak bekleyenlerin hepsi ayrıldığında iptal olur.");

var l2Deposu = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
var ortakL2 = new SayanDagitikCache(l2Deposu);
var sunucuDegeri = new Kaynak("A ve B sunucusunun ürettiği değer");

await report.MeasureAsync(
    "8) İki sunucu, ortak L2, 50 + 50 istek aynı anda",
    Expectation.Exactly(2),
    IkiSunucuAsync,
    note: "Her sunucu kendi 50 isteğini tek çağrıya indirdi, ama iki sunucu birbirinden habersiz: " +
          "ikisi de L2'ye baktı, ikisi de boş buldu, ikisi de kaynağa gitti. Stampede koruması " +
          "süreç içidir; ortak bir L2 dağıtık kilit değildir.");

await report.MeasureAsync(
    "9) Üçüncü sunucu, L2 dolu, 50 istek aynı anda",
    Expectation.Exactly(0),
    UcuncuSunucuAsync,
    note: "Kendi belleği boş bir sunucu, L2'de değeri buldu ve kaynağı hiç çağırmadı. 50 isteğin " +
          "hepsi 8. senaryoda üretilen değeri aldı. L2'nin işi kilitlemek değil, ilk sunucunun " +
          "bedelini sonrakilere ödetmemek.");

await report.MeasureAsync(
    "10) Dördüncü sunucu, aynı L2 deposu sarmalayıcısız, 50 istek aynı anda",
    Expectation.Exactly(1),
    SarmalayicisizSunucuAsync,
    note: "9. senaryodaki deponun ta kendisi, içinde aynı değer; tek fark HybridCache'e kendi " +
          "tipiyle, sarmalayıcısız verilmesi. Varsayılan uygulama düz MemoryDistributedCache'i " +
          "L1'in bir kopyası sayıp L2 olarak yok saydı: 50 isteğin hepsi kaynağın yeni ürettiği " +
          "değeri aldı. AddDistributedMemoryCache() kaydı HybridCache için L2 değildir.");

return report.Print();

async Task<int> BellekEsZamanliAsync()
{
    using var cache = new MemoryCache(new MemoryCacheOptions());
    var kaynak = new Kaynak("deger");

    var gorevler = Enumerable.Range(0, IstekSayisi)
        .Select(_ => cache.GetOrCreateAsync(Anahtar, _ => kaynak.GetirAsync()))
        .ToArray();

    kaynak.KapiyiAc();
    var sonuclar = await Task.WhenAll(gorevler);

    HepsiAyniDegerMi(sonuclar, kaynak.Deger, IstekSayisi);
    return kaynak.Cagri;
}

async Task<int> BellekSiraliAsync()
{
    using var cache = new MemoryCache(new MemoryCacheOptions());
    var kaynak = new Kaynak("deger");
    kaynak.KapiyiAc();

    var sonuclar = new List<string?>(IstekSayisi);
    for (var i = 0; i < IstekSayisi; i++)
        sonuclar.Add(await cache.GetOrCreateAsync(Anahtar, _ => kaynak.GetirAsync()));

    HepsiAyniDegerMi(sonuclar, kaynak.Deger, IstekSayisi);
    return kaynak.Cagri;
}

async Task<int> HibritEsZamanliAsync()
{
    using var sunucu = SunucuKur();
    var cache = sunucu.GetRequiredService<HybridCache>();
    var kaynak = new Kaynak("deger");

    var gorevler = Enumerable.Range(0, IstekSayisi)
        .Select(_ => Getir(cache, Anahtar, kaynak))
        .ToArray();

    kaynak.KapiyiAc();
    var sonuclar = await Task.WhenAll(gorevler);

    HepsiAyniDegerMi(sonuclar, kaynak.Deger, IstekSayisi);
    return kaynak.Cagri;
}

async Task<int> HibritOnAnahtarAsync()
{
    using var sunucu = SunucuKur();
    var cache = sunucu.GetRequiredService<HybridCache>();
    var kaynak = new Kaynak("deger");

    var gorevler = Enumerable.Range(0, IstekSayisi)
        .Select(i => Getir(cache, $"urun:{i % 10}", kaynak))
        .ToArray();

    var kapiAcilmadan = kaynak.Cagri;
    kaynak.KapiyiAc();
    var sonuclar = await Task.WhenAll(gorevler);

    if (kapiAcilmadan != kaynak.Cagri)
        throw new InvalidOperationException(
            $"Kapı açılmadan {kapiAcilmadan} çağrı başlamıştı, sonunda {kaynak.Cagri}; anahtarlar birbirini bekledi.");

    HepsiAyniDegerMi(sonuclar, kaynak.Deger, IstekSayisi);
    return kaynak.Cagri;
}

async Task<int> HibritHataAsync()
{
    using var sunucu = SunucuKur();
    var cache = sunucu.GetRequiredService<HybridCache>();
    var kaynak = new Kaynak("deger", hataVerecekCagriSayisi: 1);

    var gorevler = Enumerable.Range(0, IstekSayisi)
        .Select(_ => Getir(cache, Anahtar, kaynak))
        .ToArray();

    kaynak.KapiyiAc();
    try { await Task.WhenAll(gorevler); } catch (KaynakHatasi) { }

    var hataAlan = gorevler.Count(g => g.Exception?.InnerException is KaynakHatasi);
    if (hataAlan != IstekSayisi)
        throw new InvalidOperationException(
            $"Hatayı {IstekSayisi} isteğin {hataAlan}'{TurkishSuffix.Possessive(hataAlan)} aldı; " +
            "hata paylaşılmadı, senaryo kurulmadı.");

    var sonraki = await Getir(cache, Anahtar, kaynak);
    if (sonraki != kaynak.Deger)
        throw new InvalidOperationException($"Hatadan sonraki istek '{sonraki}' aldı; senaryo kurulmadı.");

    return kaynak.Cagri;
}

async Task<int> HibritYutulanHataAsync()
{
    using var sunucu = SunucuKur();
    var cache = sunucu.GetRequiredService<HybridCache>();
    var kaynak = new Kaynak("deger", hataVerecekCagriSayisi: 1);

    var gorevler = Enumerable.Range(0, IstekSayisi)
        .Select(_ => GetirHatayiYutarak(cache, Anahtar, kaynak))
        .ToArray();

    kaynak.KapiyiAc();
    var sonuclar = await Task.WhenAll(gorevler);

    HepsiAyniDegerMi(sonuclar, null, IstekSayisi);

    await GetirHatayiYutarak(cache, Anahtar, kaynak);

    return kaynak.Cagri;
}

async Task<int> HibritIptalAsync()
{
    using var sunucu = SunucuKur();
    var cache = sunucu.GetRequiredService<HybridCache>();
    var kaynak = new Kaynak("deger");

    var jetonlar = Enumerable.Range(0, IstekSayisi).Select(_ => new CancellationTokenSource()).ToArray();
    try
    {
        var gorevler = jetonlar
            .Select(j => Getir(cache, Anahtar, kaynak, j.Token))
            .ToArray();

        await jetonlar[0].CancelAsync();
        try { await gorevler[0]; } catch (OperationCanceledException) { }

        if (!gorevler[0].IsCanceled)
            throw new InvalidOperationException("İlk istek iptal edilmedi; senaryo kurulmadı.");

        kaynak.KapiyiAc();
        var sonuclar = await Task.WhenAll(gorevler.Skip(1));

        HepsiAyniDegerMi(sonuclar, kaynak.Deger, IstekSayisi - 1);
        return kaynak.Cagri;
    }
    finally
    {
        foreach (var j in jetonlar) j.Dispose();
    }
}

async Task<int> IkiSunucuAsync()
{
    using var a = SunucuKur(ortakL2);
    using var b = SunucuKur(ortakL2);
    var cacheA = a.GetRequiredService<HybridCache>();
    var cacheB = b.GetRequiredService<HybridCache>();
    var okumaOnce = ortakL2.Okuma;

    var gorevler = Enumerable.Range(0, IstekSayisi)
        .Select(i => Getir(i < IstekSayisi / 2 ? cacheA : cacheB, Anahtar, sunucuDegeri))
        .ToArray();

    await BekleAsync(() => ortakL2.Okuma - okumaOnce == 2,
        "İki sunucu kaynak meşgulken L2'ye bakmadı");

    sunucuDegeri.KapiyiAc();
    var sonuclar = await Task.WhenAll(gorevler);

    HepsiAyniDegerMi(sonuclar, sunucuDegeri.Deger, IstekSayisi);
    return sunucuDegeri.Cagri;
}

async Task<int> UcuncuSunucuAsync()
{
    await BekleAsync(() => ortakL2.Icerir(Anahtar), "8. senaryonun değeri L2'ye yazılmadı");

    using var c = SunucuKur(ortakL2);
    var cacheC = c.GetRequiredService<HybridCache>();
    var kaynak = new Kaynak("C sunucusunun kendi değeri");
    var okumaOnce = ortakL2.Okuma;

    var gorevler = Enumerable.Range(0, IstekSayisi / 2)
        .Select(_ => Getir(cacheC, Anahtar, kaynak))
        .ToArray();

    kaynak.KapiyiAc();
    var sonuclar = await Task.WhenAll(gorevler);

    if (ortakL2.Okuma - okumaOnce != 1)
        throw new InvalidOperationException(
            $"Üçüncü sunucu L2'ye {ortakL2.Okuma - okumaOnce} kez baktı; senaryo kurulmadı.");

    HepsiAyniDegerMi(sonuclar, sunucuDegeri.Deger, IstekSayisi / 2);
    return kaynak.Cagri;
}

async Task<int> SarmalayicisizSunucuAsync()
{
    if (!ortakL2.Icerir(Anahtar))
        throw new InvalidOperationException("L2 deposunda 8. senaryonun değeri yok; senaryo kurulmadı.");

    using var d = SunucuKur(l2Deposu);
    var cacheD = d.GetRequiredService<HybridCache>();
    var kaynak = new Kaynak("D sunucusunun kendi değeri");

    var gorevler = Enumerable.Range(0, IstekSayisi / 2)
        .Select(_ => Getir(cacheD, Anahtar, kaynak))
        .ToArray();

    kaynak.KapiyiAc();
    var sonuclar = await Task.WhenAll(gorevler);

    var geldigiYer = kaynak.Cagri == 0 ? sunucuDegeri.Deger : kaynak.Deger;
    HepsiAyniDegerMi(sonuclar, geldigiYer, IstekSayisi / 2);
    return kaynak.Cagri;
}

static ServiceProvider SunucuKur(IDistributedCache? l2 = null)
{
    var services = new ServiceCollection();
    if (l2 is not null)
        services.AddSingleton(l2);
    services.AddHybridCache();
    return services.BuildServiceProvider();
}

static Task<string> Getir(HybridCache cache, string anahtar, Kaynak kaynak, CancellationToken ct = default)
    => cache.GetOrCreateAsync(anahtar, kaynak, static (k, t) => new ValueTask<string>(k.GetirAsync(t)),
        cancellationToken: ct).AsTask();

static Task<string?> GetirHatayiYutarak(HybridCache cache, string anahtar, Kaynak kaynak)
    => cache.GetOrCreateAsync<Kaynak, string?>(anahtar, kaynak, static async (k, t) =>
    {
        try { return await k.GetirAsync(t); }
        catch (KaynakHatasi) { return null; }
    }).AsTask();

static void HepsiAyniDegerMi(IEnumerable<string?> sonuclar, string? beklenen, int adet)
{
    var liste = sonuclar.ToList();
    var dogru = liste.Count(s => s == beklenen);
    if (liste.Count != adet || dogru != adet)
        throw new InvalidOperationException(
            $"{adet} isteğin {dogru}'{TurkishSuffix.Possessive(dogru)} '{beklenen ?? "null"}' değerini aldı; " +
            "senaryo kurulmadı.");
}

static async Task BekleAsync(Func<bool> kosul, string aciklama)
{
    var sure = Stopwatch.StartNew();
    while (!kosul())
    {
        if (sure.Elapsed > TimeSpan.FromSeconds(5))
            throw new InvalidOperationException($"{aciklama}; senaryo kurulmadı.");
        await Task.Delay(10);
    }
}
