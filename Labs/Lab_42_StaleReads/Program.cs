using System.Reflection;
using FurkanTural_Labs_Application.Diagnostics;
using FurkanTural_Labs_Domain.Entities;
using FurkanTural_Labs_Persistence.Contexts;
using FurkanTural_Labs_Persistence.Interceptors;
using FurkanTural_Labs_Persistence.Registration;
using FurkanTural_Labs_Persistence.Sandbox;
using FurkanTural_Labs_Persistence.Seed;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

const int YaziSayisi = 100;
const int Artis = 1_000;

var sinir = LabsSeeder.PublishedAtOf(YaziSayisi);

await using var provider = await LabsHost.StartAsync(Assembly.GetExecutingAssembly());
var counter = provider.GetRequiredService<IQueryCounter>();
var interceptor = provider.GetRequiredService<QueryCountInterceptor>();

var report = new LabReport(
    title: "Lab_42 — Kimlik çözümlemesi: yeniden okunan kayıt veritabanındaki değeri taşıyor mu",
    claim: $"Bir context ilk {YaziSayisi} yazıyı okuyor. Ardından başka bir context aynı yazıların okunma " +
           $"sayacını {Artis:N0} artırıyor. İlk context yazılara yeniden ulaşıyor; değişen şey ulaşma yolu. " +
           "Ölçülen şey dönen yazılardan kaçının veritabanındaki sayacı taşımadığı.",
    counter: counter,
    metric: "Bayat");

await report.MeasureAsync(
    "1) Aynı context, aynı sorgu yeniden",
    Expectation.Exactly(YaziSayisi),
    () => OlcAsync(async (ctx, _) =>
        [.. (await ctx.Blogs.Where(b => b.PublishedAt <= sinir).ToListAsync()).Select(b => (b.Id, b.ViewCount))],
        beklenenKomut: 1),
    note: "Sorgu veritabanına gitti ve yeni sayaçları okudu. EF her satırın anahtarını izlenen kayıtlarda buldu, " +
          "elindeki örneği döndürdü ve okuduğu değerleri o örneğe yazmadı: 1 komut, 100 bayat yazı.");

await report.MeasureAsync(
    "2) Aynı context, FindAsync ile tek tek",
    Expectation.Exactly(YaziSayisi),
    () => OlcAsync(async (ctx, kimlikler) =>
    {
        var donen = new List<(int Id, int ViewCount)>();
        foreach (var id in kimlikler)
        {
            var yazi = await ctx.Blogs.FindAsync(id)
                ?? throw new InvalidOperationException($"{id} numaralı yazı bulunamadı.");
            donen.Add((yazi.Id, yazi.ViewCount));
        }
        return donen;
    }, beklenenKomut: 0),
    note: "FindAsync önce izlenen kayıtlara bakar. 100 yazının hepsi orada olduğu için veritabanına tek komut " +
          "gitmedi: 0 komut, 100 bayat yazı.");

await report.MeasureAsync(
    "3) Aynı context, AsNoTracking ile",
    Expectation.Exactly(0),
    () => OlcAsync(async (ctx, _) =>
        [.. (await ctx.Blogs.AsNoTracking().Where(b => b.PublishedAt <= sinir).ToListAsync()).Select(b => (b.Id, b.ViewCount))],
        beklenenKomut: 1, izlenenlerBayatKalmali: true),
    note: "Dönen liste yeni örneklerden oluşuyor ve taze. Context'in izlediği 100 örnek ise hâlâ eski sayacı " +
          "taşıyor; aynı context'te aynı yazının iki farklı değeri var.");

await report.MeasureAsync(
    "4) Aynı context, Select ile projeksiyon",
    Expectation.Exactly(0),
    () => OlcAsync(async (ctx, _) =>
        [.. (await ctx.Blogs.Where(b => b.PublishedAt <= sinir)
            .Select(b => new { b.Id, b.ViewCount })
            .ToListAsync()).Select(x => (x.Id, x.ViewCount))],
        beklenenKomut: 1, izlenenlerBayatKalmali: true),
    note: "Projeksiyon varlık döndürmediği için kimlik çözümlemesine girmez; değerler satırdan gelir. İzlenen " +
          "örnekler yine bayat.");

await report.MeasureAsync(
    "5) Aynı context, her kayda Entry.ReloadAsync()",
    Expectation.Exactly(0),
    () => OlcAsync(async (ctx, _) =>
    {
        var izlenen = ctx.ChangeTracker.Entries<Blog>().ToList();
        foreach (var kayit in izlenen)
            await kayit.ReloadAsync();
        return [.. izlenen.Select(k => (k.Entity.Id, k.Entity.ViewCount))];
    }, beklenenKomut: YaziSayisi),
    note: "Her kayıt kendi SELECT'iyle yeniden okundu ve değerleri üzerine yazıldı: 100 komut, 0 bayat yazı.");

await report.MeasureAsync(
    "6) Aynı context, ChangeTracker.Clear() ve aynı sorgu",
    Expectation.Exactly(0),
    () => OlcAsync(async (ctx, _) =>
    {
        ctx.ChangeTracker.Clear();
        return [.. (await ctx.Blogs.Where(b => b.PublishedAt <= sinir).ToListAsync()).Select(b => (b.Id, b.ViewCount))];
    }, beklenenKomut: 1),
    note: "İzlenen kayıt kalmadığı için sorgu yeni örnekler kurdu: 1 komut, 0 bayat yazı.");

await report.MeasureAsync(
    "7) Yeni context, aynı sorgu",
    Expectation.Exactly(0),
    () => OlcAsync(async (ctx, _) =>
    {
        await using var yeni = Kardes(ctx);
        return [.. (await yeni.Blogs.Where(b => b.PublishedAt <= sinir).ToListAsync()).Select(b => (b.Id, b.ViewCount))];
    }, beklenenKomut: 1),
    note: "Her iş birimine yeni context: izlenen kayıt defteri boş başlar.");

return report.Print();

Task<int> OlcAsync(
    Func<LabsDbContext, IReadOnlyList<int>, Task<List<(int Id, int ViewCount)>>> yenidenOku,
    int beklenenKomut,
    bool izlenenlerBayatKalmali = false)
    => provider.ScopedAsync(db => DataSandbox.RollbackAsync(db, async ctx =>
    {
        var ilk = await ctx.Blogs.Where(b => b.PublishedAt <= sinir).ToListAsync();
        if (ilk.Count != YaziSayisi)
            throw new InvalidOperationException($"İlk okuma {ilk.Count} yazı döndürdü, {YaziSayisi} bekleniyordu.");

        Dictionary<int, int> gercek;
        await using (var yazan = Kardes(ctx))
        {
            var guncellenen = await yazan.Blogs
                .Where(b => b.PublishedAt <= sinir)
                .ExecuteUpdateAsync(s => s.SetProperty(b => b.ViewCount, b => b.ViewCount + Artis));
            if (guncellenen != YaziSayisi)
                throw new InvalidOperationException($"Güncelleme {guncellenen} satıra dokundu, {YaziSayisi} bekleniyordu.");

            gercek = await yazan.Blogs.AsNoTracking()
                .Where(b => b.PublishedAt <= sinir)
                .ToDictionaryAsync(b => b.Id, b => b.ViewCount);
        }

        if (ilk.Any(b => b.ViewCount == gercek[b.Id]))
            throw new InvalidOperationException("Başka context'in güncellemesi ilk okunan değerleri değiştirmedi.");

        var kimlikler = gercek.Keys.Order().ToList();
        var komutOnce = counter.Count;
        var donen = await yenidenOku(ctx, kimlikler);
        var komut = counter.Count - komutOnce;

        if (donen.Count != YaziSayisi)
            throw new InvalidOperationException($"Yeniden okuma {donen.Count} yazı döndürdü, {YaziSayisi} bekleniyordu.");
        if (komut != beklenenKomut)
            throw new InvalidOperationException($"Yeniden okuma {komut} komut gönderdi, {beklenenKomut} bekleniyordu.");
        if (izlenenlerBayatKalmali && ilk.Any(b => b.ViewCount == gercek[b.Id]))
            throw new InvalidOperationException("İzlenen örneklerden biri tazelenmiş; bu yol izlenenlere dokunmamalıydı.");

        return donen.Count(x => x.ViewCount != gercek[x.Id]);
    }));

LabsDbContext Kardes(LabsDbContext sahip)
{
    var secenekler = new DbContextOptionsBuilder<LabsDbContext>()
        .UseSqlServer(sahip.Database.GetDbConnection())
        .AddInterceptors(interceptor)
        .Options;

    var kardes = new LabsDbContext(secenekler);
    kardes.Database.UseTransaction(sahip.Database.CurrentTransaction!.GetDbTransaction());
    return kardes;
}
