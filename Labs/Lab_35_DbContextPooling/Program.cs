using System.Reflection;
using FurkanTural_Labs_Application.Diagnostics;
using FurkanTural_Labs_Persistence.Registration;
using Lab_35_DbContextPooling;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

const int IstekSayisi = 20;
const int ANotu = 10;
const int BNotu = 15;

var assembly = Assembly.GetExecutingAssembly();
await using var provider = await LabsHost.StartAsync(assembly);

var connectionString = LabsHost.BuildConfiguration(assembly)
    .GetConnectionString(PersistenceServiceRegistration.ConnectionName)!;

var baglam = new IstekBaglami();
var kurulum = new DbContextOptionsBuilder<NotContext>().UseSqlServer(connectionString).Options;

string?[] donusumlu = [.. Enumerable.Range(0, IstekSayisi).Select(i => i % 2 == 0 ? "A" : "B")];
string?[] arayaKiracisiz = [.. Enumerable.Range(0, IstekSayisi).Select(i => (i % 4) switch { 0 => "A", 2 => "B", _ => null })];

await TabloyuKurAsync();
try
{
    var report = new LabReport(
        title: "Lab_35 — DbContext havuzu: bir istek başka kiracının kaç satırını görüyor",
        claim: $"İki kiracı var: A'nın {ANotu}, B'nin {BNotu} notu. Context'teki KiraciId bir global " +
               $"sorgu süzgecine bağlı. Her senaryoda {IstekSayisi} istek sırayla geliyor; değişen şey " +
               "context'in nasıl kaydedildiği ve kiracının ona ne zaman yazıldığı. Ölçülen şey isteklerin " +
               "gördüğü, kendilerine ait olmayan satırların toplamı.",
        metric: "Yabancı satır");

    await report.MeasureAsync(
        "1) AddDbContext, kiracı yalnız varsa atanıyor, araya kiracısız istekler",
        Expectation.Exactly(0),
        () => OlcAsync(s => s.AddDbContext<NotContext>(o => o.UseSqlServer(connectionString)),
            arayaKiracisiz, sp => sp.GetRequiredService<NotContext>(), KosulluAta, beklenenKurucu: IstekSayisi),
        note: "Kiracısız istekte KiraciId hiç atanmıyor ve null kalıyor; süzgeç hiçbir satır döndürmüyor. " +
              "Her istek yeni bir context aldığı için atanmayan alanın değeri her seferinde varsayılan.");

    await report.MeasureAsync(
        "2) AddDbContextPool, aynı kod",
        Expectation.Exactly(5 * ANotu + 5 * BNotu),
        () => OlcAsync(s => s.AddDbContextPool<NotContext>(o => o.UseSqlServer(connectionString)),
            arayaKiracisiz, sp => sp.GetRequiredService<NotContext>(), KosulluAta, beklenenKurucu: 1),
        note: "Tek değişiklik kayıt satırı. 20 isteğin hepsine aynı context örneği gitti ve havuz onu geri " +
              "alırken KiraciId'ye dokunmadı. A'dan sonra gelen 5 kiracısız istek A'nın 10 notunu, B'den " +
              "sonra gelen 5 istek B'nin 15 notunu gördü.");

    await report.MeasureAsync(
        "3) AddDbContextPool, kiracı her istekte koşulsuz atanıyor",
        Expectation.Exactly(0),
        () => OlcAsync(s => s.AddDbContextPool<NotContext>(o => o.UseSqlServer(connectionString)),
            arayaKiracisiz, sp => sp.GetRequiredService<NotContext>(), KosulsuzAta, beklenenKurucu: 1),
        note: "2. senaryonun aynısı, tek fark atamanın koşulsuz olması: kiracısız istekte KiraciId'ye null " +
              "yazılıyor. Aynı örnek yine 20 kez kullanıldı, sızan satır yok.");

    await report.MeasureAsync(
        "4) AddDbContext, kiracı kurucuda okunuyor, A ve B dönüşümlü",
        Expectation.Exactly(0),
        () => OlcAsync(s => s.AddDbContext<KurucudaOkuyanContext>(o => o.UseSqlServer(connectionString)),
            donusumlu, sp => sp.GetRequiredService<KurucudaOkuyanContext>(), ara: null, beklenenKurucu: IstekSayisi),
        note: "Context kiracıyı kurucusunda, isteğin bağlamından okuyor. Kurucu her istekte çalıştığı için " +
              "her istek kendi kiracısını okudu.");

    await report.MeasureAsync(
        "5) AddDbContextPool, aynı kurucu",
        Expectation.Exactly(IstekSayisi / 2 * ANotu),
        () => OlcAsync(s => s.AddDbContextPool<KurucudaOkuyanContext>(o => o.UseSqlServer(connectionString)),
            donusumlu, sp => sp.GetRequiredService<KurucudaOkuyanContext>(), ara: null, beklenenKurucu: 1),
        note: "EF Core 10 kurucunun ek parametresini havuzun servis sağlayıcısından çözdü, kurucu da yalnız " +
              "bir kez, ilk istekte çalıştı. İlk istek A'ydı: 10 B isteğinin her biri A'nın 10 notunu gördü.");

    await report.MeasureAsync(
        "6) AddDbContextPool, önceki isteğin izlediği varlıklar",
        Expectation.Exactly(0),
        () => OlcAsync(s => s.AddDbContextPool<NotContext>(o => o.UseSqlServer(connectionString)),
            donusumlu, sp => sp.GetRequiredService<NotContext>(), KosulsuzAta, beklenenKurucu: 1, izle: true),
        note: "Her istek kendi notlarını izleyerek okudu ve aynı örnek 20 kez kullanıldı, ama hiçbir istek " +
              "değişiklik izleyicisinde önceki isteğin varlığını bulmadı. Havuz EF'in kendi durumunu " +
              "sıfırlıyor; sizin eklediğiniz alanı değil.");

    await report.MeasureAsync(
        "7) AddPooledDbContextFactory, kiracıyı her kiralamada atayan fabrika, araya kiracısız istekler",
        Expectation.Exactly(0),
        () => OlcAsync(s =>
            {
                s.AddScoped<KiraciliFabrika>();
                s.AddScoped(sp => sp.GetRequiredService<KiraciliFabrika>().CreateDbContext());
                s.AddPooledDbContextFactory<NotContext>(o => o.UseSqlServer(connectionString));
            },
            arayaKiracisiz, sp => sp.GetRequiredService<NotContext>(), ara: null, beklenenKurucu: 1),
        note: "2. senaryonun istek dizisi, havuzu yine tek örnek. Kiracıyı istek kodu değil, context'i " +
              "kiralayan fabrika yazıyor ve her kiralamada, kiracı yoksa null olarak yazıyor.");

    return report.Print();
}
finally
{
    await TabloyuKaldirAsync();
}

async Task<int> OlcAsync(
    Action<IServiceCollection> kaydet,
    string?[] sira,
    Func<IServiceProvider, NotBaglami> coz,
    Action<NotBaglami, string?>? ara,
    int beklenenKurucu,
    bool izle = false)
{
    var services = new ServiceCollection();
    services.AddSingleton(baglam);
    kaydet(services);
    await using var kok = services.BuildServiceProvider();

    NotBaglami.KurucuSifirla();

    var yabanci = 0;
    foreach (var kiraci in sira)
        yabanci += await IstekAsync(kok, kiraci, coz, ara, izle);

    if (NotBaglami.Kurucu != beklenenKurucu)
        throw new InvalidOperationException(
            $"{sira.Length} istekte context kurucusu {NotBaglami.Kurucu} kez çalıştı, {beklenenKurucu} bekleniyordu; senaryo kurulmadı.");

    return yabanci;
}

async Task<int> IstekAsync(
    IServiceProvider kok, string? kiraci, Func<IServiceProvider, NotBaglami> coz, Action<NotBaglami, string?>? ara, bool izle)
{
    baglam.Kiraci = kiraci;
    await using var kapsam = kok.CreateAsyncScope();
    var db = coz(kapsam.ServiceProvider);
    ara?.Invoke(db, kiraci);

    if (!izle)
    {
        var sahipler = await db.Notlar.AsNoTracking().Select(n => n.KiraciId).ToListAsync();
        TamKumeMi(sahipler);
        return sahipler.Count(s => s != kiraci);
    }

    var notlar = await db.Notlar.ToListAsync();
    TamKumeMi([.. notlar.Select(n => n.KiraciId)]);

    var izlenen = db.ChangeTracker.Entries<Not>().ToList();
    var kendi = izlenen.Count(e => e.Entity.KiraciId == kiraci);
    if (kendi != notlar.Count)
        throw new InvalidOperationException(
            $"İstek {notlar.Count} not okudu ama değişiklik izleyicisinde kendi {kendi} notu var; senaryo kurulmadı.");

    return izlenen.Count(e => e.Entity.KiraciId != kiraci);
}

static void KosulluAta(NotBaglami db, string? kiraci)
{
    if (kiraci is not null)
        db.KiraciId = kiraci;
}

static void KosulsuzAta(NotBaglami db, string? kiraci) => db.KiraciId = kiraci;

static void TamKumeMi(List<string> sahipler)
{
    var tam = sahipler.Count == 0
        || (sahipler.All(s => s == "A") && sahipler.Count == ANotu)
        || (sahipler.All(s => s == "B") && sahipler.Count == BNotu);
    if (!tam)
        throw new InvalidOperationException(
            $"İstek {sahipler.Count} satır gördü ve bu tek bir kiracının tam kümesi değil; süzgeç kurulmadı.");
}

async Task TabloyuKurAsync()
{
    await using var db = new NotContext(kurulum);
    await db.Database.ExecuteSqlRawAsync(NotBaglami.OlusturSql);
    db.Notlar.AddRange(Enumerable.Range(1, ANotu).Select(i => new Not { KiraciId = "A", Baslik = $"A kiracısının notu #{i}" }));
    db.Notlar.AddRange(Enumerable.Range(1, BNotu).Select(i => new Not { KiraciId = "B", Baslik = $"B kiracısının notu #{i}" }));
    await db.SaveChangesAsync();
}

async Task TabloyuKaldirAsync()
{
    await using var db = new NotContext(kurulum);
    await db.Database.ExecuteSqlRawAsync(NotBaglami.KaldirSql);
}
