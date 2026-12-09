using System.Reflection;
using FurkanTural_Labs_Application.Diagnostics;
using FurkanTural_Labs_Persistence.Contexts;
using FurkanTural_Labs_Persistence.Registration;
using FurkanTural_Labs_Persistence.Seed;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

const int YaziSayisi = 100;
const int EnAzYorum = 2;
const int EnCokYorum = 5;

var sinir = LabsSeeder.PublishedAtOf(YaziSayisi);

await using var provider = await LabsHost.StartAsync(Assembly.GetExecutingAssembly());
var counter = provider.GetRequiredService<IQueryCounter>();

var toplamYorum = await provider.ScopedAsync(db =>
    db.Comments.AsNoTracking().CountAsync(c => c.Blog.PublishedAt <= sinir));

var yorumsuzYazi = await provider.ScopedAsync(db =>
    db.Blogs.AsNoTracking().CountAsync(b => b.PublishedAt <= sinir && b.Comments.Count < EnAzYorum));

if (yorumsuzYazi != 0 || toplamYorum < YaziSayisi * EnAzYorum || toplamYorum > YaziSayisi * EnCokYorum)
    throw new InvalidOperationException(
        $"Tohum beklenen biçimde değil: {yorumsuzYazi} yazının yorumu {EnAzYorum}'den az, toplam {toplamYorum} yorum.");

var report = new LabReport(
    title: "Lab_42 — Filtreli Include: son yorum sorgusu koleksiyona kaç yorum bırakıyor",
    claim: $"İlk {YaziSayisi} yazının her birinin {EnAzYorum}–{EnCokYorum} yorumu var, toplam {toplamYorum}. " +
           "Liste sayfası her yazının yalnızca son yorumunu Include(b => b.Comments.OrderByDescending(c => c.Id).Take(1)) " +
           "ile yüklüyor. Değişen şey aynı context'te daha önce ne okunduğu. Ölçülen şey yazıların Comments " +
           "koleksiyonlarındaki yorumların toplamı.",
    counter: counter,
    metric: "Yorum");

await report.MeasureAsync(
    "1) Taze context",
    Expectation.Exactly(YaziSayisi),
    () => provider.ScopedAsync(db => SonYorumlariSayAsync(db, izle: true)),
    note: "Filtre yazıldığı gibi çalıştı: her yazıda 1 yorum.");

await report.MeasureAsync(
    "2) Aynı context, önce her yazının ilk yorumu okundu",
    Expectation.Exactly(2 * YaziSayisi),
    () => provider.ScopedAsync(async db =>
    {
        var ilkYorumlar = await db.Blogs
            .Where(b => b.PublishedAt <= sinir)
            .Select(b => b.Comments.OrderBy(c => c.Id).First())
            .ToListAsync();
        if (ilkYorumlar.Count != YaziSayisi)
            throw new InvalidOperationException($"İlk yorum sorgusu {ilkYorumlar.Count} yorum döndürdü.");

        return await SonYorumlariSayAsync(db, izle: true);
    }),
    note: "Başka bir bileşen için okunan ilk yorumlar izleniyordu. Yazılar izlenmeye başlayınca EF bu yorumları " +
          "yabancı anahtarlarına göre koleksiyonlara bağladı: her yazıda ilk ve son yorum, 2 yorum.");

await report.MeasureAsync(
    "3) Aynı context, önce yazıların bütün yorumları okundu",
    Expectation.Exactly(toplamYorum),
    () => provider.ScopedAsync(async db =>
    {
        await ButunYorumlariOkuAsync(db);
        return await SonYorumlariSayAsync(db, izle: true);
    }),
    note: "Filtrenin hiçbir etkisi kalmadı: koleksiyonlar izlenen bütün yorumlarla doldu.");

await report.MeasureAsync(
    "4) AsNoTracking, önce bütün yorumlar okundu",
    Expectation.Exactly(YaziSayisi),
    () => provider.ScopedAsync(async db =>
    {
        await ButunYorumlariOkuAsync(db);
        return await SonYorumlariSayAsync(db, izle: false);
    }),
    note: "İzlenmeyen sorgu yeni örnekler kurar ve izlenen kayıtlara bağlanmaz: her yazıda 1 yorum.");

await report.MeasureAsync(
    "5) ChangeTracker.Clear(), önce bütün yorumlar okundu",
    Expectation.Exactly(YaziSayisi),
    () => provider.ScopedAsync(async db =>
    {
        await ButunYorumlariOkuAsync(db);
        db.ChangeTracker.Clear();
        return await SonYorumlariSayAsync(db, izle: true);
    }),
    note: "İzlenen yorum kalmadığı için bağlanacak bir şey yok: her yazıda 1 yorum.");

return report.Print();

async Task ButunYorumlariOkuAsync(LabsDbContext db)
{
    var yorumlar = await db.Comments.Where(c => c.Blog.PublishedAt <= sinir).ToListAsync();
    if (yorumlar.Count != toplamYorum)
        throw new InvalidOperationException($"Yorum sorgusu {yorumlar.Count} yorum döndürdü, {toplamYorum} bekleniyordu.");
}

async Task<int> SonYorumlariSayAsync(LabsDbContext db, bool izle)
{
    var sorgu = db.Blogs
        .Where(b => b.PublishedAt <= sinir)
        .Include(b => b.Comments.OrderByDescending(c => c.Id).Take(1));

    var satirOnce = counter.RowCount;
    var yazilar = await (izle ? sorgu : sorgu.AsNoTracking()).ToListAsync();
    var okunanSatir = counter.RowCount - satirOnce;

    if (yazilar.Count != YaziSayisi)
        throw new InvalidOperationException($"Yazı sorgusu {yazilar.Count} yazı döndürdü, {YaziSayisi} bekleniyordu.");
    if (okunanSatir != YaziSayisi)
        throw new InvalidOperationException($"Filtreli sorgu {okunanSatir} satır okudu, {YaziSayisi} bekleniyordu.");

    var sonYorumlar = await db.Comments.AsNoTracking()
        .Where(c => c.Blog.PublishedAt <= sinir)
        .GroupBy(c => c.BlogId)
        .Select(g => new { BlogId = g.Key, SonId = g.Max(c => c.Id) })
        .ToDictionaryAsync(x => x.BlogId, x => x.SonId);

    if (yazilar.Any(b => b.Comments.All(c => c.Id != sonYorumlar[b.Id])))
        throw new InvalidOperationException("Bir yazının koleksiyonunda son yorumu yok.");

    return yazilar.Sum(b => b.Comments.Count);
}
