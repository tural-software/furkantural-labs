using System.Reflection;
using FurkanTural_Labs_Application.Diagnostics;
using FurkanTural_Labs_Domain.Entities;
using FurkanTural_Labs_Persistence.Contexts;
using FurkanTural_Labs_Persistence.Registration;
using FurkanTural_Labs_Persistence.Seed;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

const int YaziSayisi = 1_000;
const int KategoriSayisi = 10;

var sinir = LabsSeeder.PublishedAtOf(YaziSayisi);

await using var provider = await LabsHost.StartAsync(Assembly.GetExecutingAssembly());
var counter = provider.GetRequiredService<IQueryCounter>();

var baglantiSayisi = await provider.ScopedAsync(db =>
    db.BlogCategories.AsNoTracking().CountAsync(bc => bc.Blog.PublishedAt <= sinir));

var kullanilanKategori = await provider.ScopedAsync(db =>
    db.BlogCategories.AsNoTracking()
        .Where(bc => bc.Blog.PublishedAt <= sinir)
        .Select(bc => bc.CategoryId)
        .Distinct()
        .CountAsync());

if (kullanilanKategori != KategoriSayisi || baglantiSayisi < YaziSayisi || baglantiSayisi > 3 * YaziSayisi)
    throw new InvalidOperationException(
        $"Tohum beklenen biçimde değil: {kullanilanKategori} kategori, {baglantiSayisi} bağlantı.");

var report = new LabReport(
    title: "Lab_42 — AsNoTracking: on kategori açılır listede kaç seçenek oluyor",
    claim: $"İlk {YaziSayisi:N0} yazı kategorileriyle birlikte okunuyor: {baglantiSayisi:N0} yazı–kategori bağlantısı, " +
           $"{KategoriSayisi} farklı kategori. Filtre için açılır liste yazıların kategorilerinden Distinct() ile kuruluyor. " +
           "Değişen şey sorgunun kimlik çözümlemesi yapıp yapmadığı. Ölçülen şey listedeki seçenek sayısı.",
    counter: counter,
    metric: "Seçenek");

await report.MeasureAsync(
    "1) İzlenen sorgu, Distinct()",
    Expectation.Exactly(KategoriSayisi),
    () => provider.ScopedAsync(async db =>
        AcilirListe(await YazilariOkuAsync(db, q => q, izlenmeli: true)).Distinct().Count()),
    note: "Her kategori satırı izlenen tek örneğe çözüldü: 10 örnek, 10 seçenek.");

await report.MeasureAsync(
    "2) AsNoTracking, Distinct()",
    Expectation.Exactly(baglantiSayisi),
    () => provider.ScopedAsync(async db =>
        AcilirListe(await YazilariOkuAsync(db, q => q.AsNoTracking(), izlenmeli: false)).Distinct().Count()),
    note: "Kimlik çözümlemesi yok: her bağlantı satırı yeni bir Category örneği kurdu. Category Equals'ı ezmediği " +
          "için Distinct() referansları karşılaştırdı ve hiçbirini birleştirmedi.");

await report.MeasureAsync(
    "3) AsNoTrackingWithIdentityResolution, Distinct()",
    Expectation.Exactly(KategoriSayisi),
    () => provider.ScopedAsync(async db =>
        AcilirListe(await YazilariOkuAsync(db, q => q.AsNoTrackingWithIdentityResolution(), izlenmeli: false)).Distinct().Count()),
    note: "Sorgu kendi içinde kimlik çözümlemesi yaptı, ama sonuçları izlemeye almadı: 10 örnek, 10 seçenek.");

await report.MeasureAsync(
    "4) AsNoTracking, DistinctBy(c => c.Id)",
    Expectation.Exactly(KategoriSayisi),
    () => provider.ScopedAsync(async db =>
        AcilirListe(await YazilariOkuAsync(db, q => q.AsNoTracking(), izlenmeli: false)).DistinctBy(c => c.Id).Count()),
    note: "Örnekler yine ayrı ayrı kuruldu; liste anahtara göre tekilleştirildi.");

await report.MeasureAsync(
    "5) Projeksiyon, Distinct() SQL'de",
    Expectation.Exactly(KategoriSayisi),
    () => provider.ScopedAsync(async db =>
    {
        var secenekler = await db.BlogCategories
            .Where(bc => bc.Blog.PublishedAt <= sinir)
            .Select(bc => new { bc.Category.Id, bc.Category.Name })
            .Distinct()
            .ToListAsync();

        if (db.ChangeTracker.Entries().Any())
            throw new InvalidOperationException("Projeksiyon bir varlığı izlemeye aldı.");

        return secenekler.Count;
    }),
    note: "Liste tek sorguda, veritabanında tekilleştirildi; ne yazı ne bağlantı belleğe geldi.");

return report.Print();

async Task<List<Blog>> YazilariOkuAsync(
    LabsDbContext db, Func<IQueryable<Blog>, IQueryable<Blog>> izleme, bool izlenmeli)
{
    var yazilar = await izleme(db.Blogs
            .Where(b => b.PublishedAt <= sinir)
            .Include(b => b.BlogCategories)
            .ThenInclude(bc => bc.Category))
        .ToListAsync();

    if (yazilar.Count != YaziSayisi)
        throw new InvalidOperationException($"Yazı sorgusu {yazilar.Count} yazı döndürdü, {YaziSayisi} bekleniyordu.");

    var okunanBaglanti = yazilar.Sum(b => b.BlogCategories.Count);
    if (okunanBaglanti != baglantiSayisi)
        throw new InvalidOperationException($"{okunanBaglanti} bağlantı okundu, {baglantiSayisi} bekleniyordu.");

    if (counter.Count != 1)
        throw new InvalidOperationException($"Okuma {counter.Count} komut gönderdi, 1 bekleniyordu.");

    if (db.ChangeTracker.Entries().Any() != izlenmeli)
        throw new InvalidOperationException(izlenmeli
            ? "İzlenen sorgu hiçbir varlığı izlemeye almadı."
            : "İzlenmeyen sorgu varlıkları izlemeye aldı.");

    return yazilar;
}

static IEnumerable<Category> AcilirListe(IEnumerable<Blog> yazilar)
    => yazilar.SelectMany(b => b.BlogCategories).Select(bc => bc.Category);
