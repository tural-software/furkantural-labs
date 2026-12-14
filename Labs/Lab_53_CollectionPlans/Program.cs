using System.Reflection;
using FurkanTural_Labs_Application.Diagnostics;
using FurkanTural_Labs_Persistence.Registration;
using Lab_53_CollectionPlans;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

var assembly = Assembly.GetExecutingAssembly();
await using var provider = await LabsHost.StartAsync(assembly);

var connectionString = LabsHost.BuildConfiguration(assembly)
    .GetConnectionString(PersistenceServiceRegistration.ConnectionName)!;

var kosu = Guid.NewGuid().ToString("N");
var varsayilan = Secenekler(mod: null);
var tekParametre = Secenekler(ParameterTranslationMode.Parameter);
var sabit = Secenekler(ParameterTranslationMode.Constant);

await KosAsync(YaziContext.OlusturSql);

try
{
    var report = new LabReport(
        title: "Lab_53 — Contains ile Id listesi: aynı sorgu SQL Server'ın plan önbelleğinde kaç kayıt bıraktı",
        claim: "Her senaryo aynı LINQ sorgusunu, Where(y => ids.Contains(y.Id)), en fazla 100 elemanlı Id listeleriyle çalıştırıyor. " +
               "Değişen yalnızca listelerin uzunluğu ve EF Core'un listeyi SQL'e çevirme modu. Ölçülen şey, senaryonun etiketini " +
               "taşıyan sorgu metinleri için sys.dm_exec_cached_plans'ta kaç kayıt oluştuğu.",
        metric: "Plan");

    await report.MeasureAsync(
        "1) EF Core 10 varsayılanı, uzunluğu 1'den 100'e 100 liste",
        Expectation.Exactly(15),
        () => CalistirAsync(varsayilan, 1, Uzunluklar(1, 100)),
        note: "EF Core 15 farklı metin gönderiyor (Lab_53_CollectionTexts); SQL Server her metne ayrı bir kayıt açtı.");

    await report.MeasureAsync(
        "2) EF Core 10 varsayılanı, 7 elemanlı 100 farklı liste",
        Expectation.Exactly(1),
        () => CalistirAsync(varsayilan, 2, YediliListeler(100)),
        note: "Değerler parametrede; 100 çalıştırma aynı metni ve aynı planı kullandı.");

    await report.MeasureAsync(
        "3) UseParameterizedCollectionMode(Parameter), uzunluğu 1'den 100'e 100 liste",
        Expectation.Exactly(1),
        () => CalistirAsync(tekParametre, 3, Uzunluklar(1, 100)),
        note: "Liste tek bir JSON parametresi; uzunluk metne girmiyor.");

    await report.MeasureAsync(
        "4) UseParameterizedCollectionMode(Constant), uzunluğu 1'den 100'e 100 liste",
        Expectation.Exactly(100),
        () => CalistirAsync(sabit, 4, Uzunluklar(1, 100)),
        note: "Değerler metnin içinde; SQL Server 100 metni birleştirmedi, 100 kayıt açtı.");

    return report.Print();
}
finally
{
    await KosAsync(YaziContext.KaldirSql);
}

DbContextOptions<YaziContext> Secenekler(ParameterTranslationMode? mod)
    => new DbContextOptionsBuilder<YaziContext>()
        .UseSqlServer(connectionString, o =>
        {
            if (mod is ParameterTranslationMode secilen)
                o.UseParameterizedCollectionMode(secilen);
        })
        .Options;

async Task KosAsync(string komut)
{
    await using var db = new YaziContext(varsayilan);
    await db.Database.ExecuteSqlRawAsync(komut);
}

async Task<int> CalistirAsync(DbContextOptions<YaziContext> secenek, int senaryo, IEnumerable<List<int>> listeler)
{
    var etiket = $"Lab53.{kosu}.{senaryo}.";
    await using var db = new YaziContext(secenek);

    foreach (var ids in listeler)
    {
        var donen = await db.Yazilar.TagWith(etiket)
            .Where(y => ids.Contains(y.Id))
            .Select(y => y.Id)
            .ToListAsync();
        if (donen.Count != ids.Count)
            throw new InvalidOperationException($"{etiket} {ids.Count} Id istendi, {donen.Count} satır döndü.");
    }

    var desen = $"%{etiket}%";
    var sayilar = await db.Database.SqlQuery<int>($"""
        SELECT COUNT(*) AS [Value]
        FROM sys.dm_exec_cached_plans AS p
        CROSS APPLY sys.dm_exec_sql_text(p.plan_handle) AS t
        WHERE t.[text] LIKE {desen}
        """).ToListAsync();

    return sayilar[0];
}

static IEnumerable<List<int>> Uzunluklar(int ilk, int son)
    => Enumerable.Range(ilk, son - ilk + 1).Select(n => Enumerable.Range(1, n).ToList());

static IEnumerable<List<int>> YediliListeler(int adet)
    => Enumerable.Range(0, adet).Select(k => Enumerable.Range(k * 7 + 1, 7).ToList());
