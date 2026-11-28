using System.Linq.Expressions;
using System.Reflection;
using FurkanTural_Labs_Application.Diagnostics;
using FurkanTural_Labs_Domain.Entities;
using FurkanTural_Labs_Persistence.Contexts;
using FurkanTural_Labs_Persistence.Diagnostics;
using FurkanTural_Labs_Persistence.Interceptors;
using FurkanTural_Labs_Persistence.Registration;
using Lab_34_QueryCache;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

const int IstekSayisi = 1000;
const int FarkliDeger = 10;

var assembly = Assembly.GetExecutingAssembly();
await using var provider = await LabsHost.StartAsync(assembly);

var connectionString = LabsHost.BuildConfiguration(assembly)
    .GetConnectionString(PersistenceServiceRegistration.ConnectionName)!;

int[] idler;
await using (var scope = provider.CreateAsyncScope())
{
    var context = scope.ServiceProvider.GetRequiredService<LabsDbContext>();
    idler = await context.Blogs.AsNoTracking()
        .OrderBy(b => b.Id)
        .Select(b => b.Id)
        .Take(IstekSayisi)
        .ToArrayAsync();
}

if (idler.Length != IstekSayisi || idler.Distinct().Count() != IstekSayisi)
    throw new InvalidOperationException($"{IstekSayisi} farklı Id bekleniyordu, {idler.Distinct().Count()} bulundu.");

var onDeger = Enumerable.Range(0, IstekSayisi).Select(i => idler[i % FarkliDeger]).ToArray();

var report = new LabReport(
    title: "Lab_34 — Sorgu önbelleği: yalnızca değeri değişen bir sorgu kaç kez derleniyor",
    claim: $"Her senaryoda aynı soru {IstekSayisi:N0} kez soruluyor: Id'si verilen blog. Değişen şey " +
           "değerin sorguya nasıl girdiği; ölçülen şey EF Core'un sorguyu kaç kez derlediği. " +
           "Her senaryo boş bir sorgu önbelleğiyle başlıyor ve her istek kendi context'ini açıyor.",
    metric: "Derleme");

await report.MeasureAsync(
    "1) Lambda içinde yerel değişken, 1.000 farklı Id",
    Expectation.Exactly(1),
    () => OlcAsync(idler, farkliSql: 1,
        (c, id) => c.Blogs.AsNoTracking().Where(b => b.Id == id).FirstOrDefaultAsync()),
    note: "Derleyici id'yi bir kapanış nesnesinin alanına koyuyor, EF de o alana erişimi parametreye " +
          "çeviriyor. Ağaç her istekte aynı: ilk istek derledi, kalan 999'u hazır planı kullandı.");

await report.MeasureAsync(
    "2) Elle kurulan ifade, Expression.Constant, 1.000 farklı Id",
    Expectation.Exactly(IstekSayisi),
    () => OlcAsync(idler, farkliSql: IstekSayisi,
        (c, id) => c.Blogs.AsNoTracking().Where(IdSabitle(id)).FirstOrDefaultAsync()),
    note: "Aynı filtre, tek fark değerin ağaca sabit olarak gömülmesi. EF lambda içindeki bir sabiti " +
          "parametreye çevirmiyor, önbellek anahtarı da sabitleri değeriyle karşılaştırıyor: her Id " +
          "yeni bir anahtar, her istek yeni bir derleme.");

await report.MeasureAsync(
    "3) Aynı ifade, 1.000 istek ama 10 farklı Id",
    Expectation.Exactly(FarkliDeger),
    () => OlcAsync(onDeger, farkliSql: FarkliDeger,
        (c, id) => c.Blogs.AsNoTracking().Where(IdSabitle(id)).FirstOrDefaultAsync()),
    note: "Önbellek çalışıyor, ama anahtarı değerin kendisi. 10 farklı değer 10 derleme; kalan 990 " +
          "istek önbellekten döndü. Bedeli sabitin varlığı değil, aldığı farklı değer sayısı belirliyor.");

await report.MeasureAsync(
    "4) Elle kurulan ifade, değer bir nesnenin alanında, 1.000 farklı Id",
    Expectation.Exactly(1),
    () => OlcAsync(idler, farkliSql: 1,
        (c, id) => c.Blogs.AsNoTracking().Where(IdKutudan(id)).FirstOrDefaultAsync()),
    note: "2. senaryonun kurucusu, tek fark değerin bir nesneye konup alanından okunması. EF " +
          "değerlendirilebilen her üye erişimini yakalanmış değişken sayıp parametreye çeviriyor; " +
          "derleyicinin lambdada kendiliğinden yaptığı şeyin elle yapılmış hâli.");

await report.MeasureAsync(
    "5) EF.Constant, 1.000 farklı Id",
    Expectation.Exactly(1),
    () => OlcAsync(idler, farkliSql: IstekSayisi,
        (c, id) => c.Blogs.AsNoTracking().Where(b => b.Id == EF.Constant(id)).FirstOrDefaultAsync()),
    note: "Değer SQL'e sabit olarak yazıldı; veritabanına 1.000 farklı metin gitti. Yine de tek " +
          "derleme: EF.Constant önbellek anahtarında parametre olarak kalıyor, sabite çevrilmesi " +
          "derlemeden sonra, SQL metni üretilirken yapılıyor.");

await report.MeasureAsync(
    "6) FromSqlRaw, Id metnin içinde, 1.000 farklı Id",
    Expectation.Exactly(IstekSayisi),
    () => OlcAsync(idler, farkliSql: IstekSayisi,
        (c, id) => c.Blogs.FromSqlRaw("SELECT * FROM [Blogs] WHERE [Id] = " + id)
            .AsNoTracking().FirstOrDefaultAsync()),
    note: "SQL metni sorgu kökünün bir parçası ve önbellek anahtarına metin olarak giriyor. Her Id " +
          "yeni bir metin, her metin yeni bir derleme; üstelik değer kaçışsız biçimde SQL'e yazılıyor.");

await report.MeasureAsync(
    "7) FromSql, Id parametre, 1.000 farklı Id",
    Expectation.Exactly(1),
    () => OlcAsync(idler, farkliSql: 1,
        (c, id) => c.Blogs.FromSql($"SELECT * FROM [Blogs] WHERE [Id] = {id}")
            .AsNoTracking().FirstOrDefaultAsync()),
    note: "6. senaryonun sorgusu, FormattableString ile. Metin yer tutucusuyla sabit kalıyor, değer " +
          "parametreye dönüşüyor: tek metin, tek derleme.");

var idIleGetir = EF.CompileAsyncQuery(
    (LabsDbContext c, int id) => c.Blogs.AsNoTracking().FirstOrDefault(b => b.Id == id));

await report.MeasureAsync(
    "8) EF.CompileAsyncQuery, 1.000 farklı Id",
    Expectation.Exactly(1),
    () => OlcAsync(idler, farkliSql: 1, (c, id) => idIleGetir(c, id)),
    note: "Derleme sayısı 1. senaryonunkiyle aynı. Derlenmiş sorgu, önbelleği zaten kirletmeyen bir " +
          "sorgunun derleme sayısını düşürmüyor; düşürebileceği bir şey yok.");

return report.Print();

async Task<int> OlcAsync(int[] sira, int farkliSql, Func<LabsDbContext, int, Task<Blog?>> getir)
{
    var derleme = new DerlemeSayaci();
    var komutlar = new QueryCounter { CaptureSql = true };
    using var onbellek = new MemoryCache(new MemoryCacheOptions());

    var secenekler = new DbContextOptionsBuilder<LabsDbContext>()
        .UseSqlServer(connectionString)
        .UseMemoryCache(onbellek)
        .AddInterceptors(derleme, new QueryCountInterceptor(komutlar))
        .Options;

    foreach (var id in sira)
    {
        await using var context = new LabsDbContext(secenekler);
        var blog = await getir(context, id);
        if (blog?.Id != id)
            throw new InvalidOperationException(
                $"{id} numaralı blog istendi, {blog?.Id.ToString() ?? "hiçbiri"} geldi; senaryo kurulmadı.");
    }

    if (komutlar.Count != sira.Length)
        throw new InvalidOperationException(
            $"{sira.Length} istek için {komutlar.Count} komut gitti; senaryo kurulmadı.");

    var gidenSql = komutlar.Commands.Distinct().Count();
    if (gidenSql != farkliSql)
        throw new InvalidOperationException(
            $"Veritabanına {gidenSql} farklı SQL metni gitti, {farkliSql} bekleniyordu; senaryo kurulmadı.");

    return derleme.Sayi;
}

static Expression<Func<Blog, bool>> IdSabitle(int id)
{
    var b = Expression.Parameter(typeof(Blog), "b");
    return Expression.Lambda<Func<Blog, bool>>(
        Expression.Equal(Expression.Property(b, nameof(Blog.Id)), Expression.Constant(id)), b);
}

static Expression<Func<Blog, bool>> IdKutudan(int id)
{
    var b = Expression.Parameter(typeof(Blog), "b");
    var deger = Expression.Field(Expression.Constant(new Kutu<int>(id)), nameof(Kutu<int>.Deger));
    return Expression.Lambda<Func<Blog, bool>>(
        Expression.Equal(Expression.Property(b, nameof(Blog.Id)), deger), b);
}
