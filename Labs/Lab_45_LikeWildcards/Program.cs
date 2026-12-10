using System.Reflection;
using Dapper;
using FurkanTural_Labs_Application.Diagnostics;
using FurkanTural_Labs_Persistence.Registration;
using Lab_45_LikeWildcards;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

var assembly = Assembly.GetExecutingAssembly();
await using var provider = await LabsHost.StartAsync(assembly);

var connectionString = LabsHost.BuildConfiguration(assembly)
    .GetConnectionString(PersistenceServiceRegistration.ConnectionName)!;
var kurulum = new DbContextOptionsBuilder<YaziContext>().UseSqlServer(connectionString).Options;

var yazilar = Basliklar.Olustur();

await using (var db = new YaziContext(kurulum))
{
    await db.Database.ExecuteSqlRawAsync(YaziContext.OlusturSql);
    db.Yazilar.AddRange(yazilar);
    await db.SaveChangesAsync();
}

try
{
    var report = new LabReport(
        title: "Lab_45 — LIKE araması: aranan metin joker karakter içerince kaç satır dönüyor",
        claim: $"Tabloda {Basliklar.Toplam} başlık var. Başlıkların {Basliklar.YuzdeIceren} tanesinde '%', " +
               $"{Basliklar.AltCizgiIceren} tanesinde '_', {Basliklar.AuthorizeIceren} tanesinde '[Authorize]' ve " +
               $"{Basliklar.TempIceren} tanesinde '{Basliklar.Temp}' geçiyor. Senaryolar bu metinleri farklı yollarla " +
               "arıyor. Ölçülen şey aramanın döndürdüğü satır sayısı; doğru arama yalnızca metni gerçekten içeren " +
               "başlıkları döndürür.",
        metric: "Satır");

    await report.MeasureAsync(
        "1) EF Core Contains(\"%\")",
        Expectation.Exactly(Basliklar.YuzdeIceren),
        () => SayAsync(db => EfContains(db, Basliklar.Yuzde), Basliklar.Yuzde),
        note: "EF Core aranan metni parametreye koyarken jokerleri kaçışladı; yalnızca '%' içeren başlıklar geldi.");

    await report.MeasureAsync(
        "2) EF.Functions.Like, kaçışsız desen, aranan = \"%\"",
        Expectation.Exactly(Basliklar.Toplam),
        () => SayAsync(db => EfLike(db, Desen.Ham(Basliklar.Yuzde))),
        note: "Aranan '%' desenin parçası oldu: '%%%' her başlığa uyar.");

    await report.MeasureAsync(
        "3) Dapper LIKE '%' + @Aranan + '%', aranan = \"%\"",
        Expectation.Exactly(Basliklar.Toplam),
        () => SayAsync(db => DapperAsync(db, YaziContext.HamSql, new { Aranan = Basliklar.Yuzde })),
        note: "Parametre enjeksiyonu engelledi, deseni değil: SQL tarafında birleştirilen değer yine joker.");

    await report.MeasureAsync(
        "4) EF Core Contains(\"_\")",
        Expectation.Exactly(Basliklar.AltCizgiIceren),
        () => SayAsync(db => EfContains(db, Basliklar.AltCizgi), Basliklar.AltCizgi));

    await report.MeasureAsync(
        "5) EF.Functions.Like, kaçışsız desen, aranan = \"_\"",
        Expectation.Exactly(Basliklar.Toplam),
        () => SayAsync(db => EfLike(db, Desen.Ham(Basliklar.AltCizgi))),
        note: "'_' tek bir herhangi karakter demek; en az bir karakteri olan her başlık uydu.");

    await report.MeasureAsync(
        "6) EF Core Contains(\"[Authorize]\")",
        Expectation.Exactly(Basliklar.AuthorizeIceren),
        () => SayAsync(db => EfContains(db, Basliklar.Authorize), Basliklar.Authorize));

    await report.MeasureAsync(
        "7) EF.Functions.Like, kaçışsız desen, aranan = \"[Authorize]\"",
        Expectation.Exactly(Basliklar.Toplam),
        () => SayAsync(db => EfLike(db, Desen.Ham(Basliklar.Authorize))),
        note: "'[Authorize]' bir karakter kümesi oldu: A, u, t, h, o, r, i, z, e harflerinden birini içeren her başlık.");

    await report.MeasureAsync(
        $"8) Dapper LIKE '%' + @Aranan + '%', aranan = \"{Basliklar.Temp}\"",
        Expectation.Exactly(Basliklar.TempIceren),
        () => SayAsync(db => DapperAsync(db, YaziContext.HamSql, new { Aranan = Basliklar.Temp }), Basliklar.Temp),
        note: "Joker yok; ters bölü ESCAPE bildirilmediği için sıradan bir karakter ve kaçışsız arama doğru çalıştı.");

    await report.MeasureAsync(
        "9) Ters bölüyle kaçışlandı, ESCAPE yok, aranan = \"%\"",
        Expectation.Exactly(Basliklar.TersBoluIceren),
        () => SayAsync(
            db => DapperAsync(db, YaziContext.DesenSql, new { Desen = Desen.TersBoluyle(Basliklar.Yuzde) }),
            Basliklar.TersBolu),
        note: "Desen '%\\%%' oldu. ESCAPE bildirilmeyince ters bölü sıradan karakter, ardındaki '%' yine joker: " +
              "ters bölü içeren tek başlık geldi, '%' içeren üç başlığın hiçbiri gelmedi.");

    await report.MeasureAsync(
        $"10) Ters bölüyle kaçışlandı, ESCAPE yok, aranan = \"{Basliklar.Temp}\"",
        Expectation.Exactly(0),
        () => SayAsync(db => DapperAsync(db, YaziContext.DesenSql, new { Desen = Desen.TersBoluyle(Basliklar.Temp) })),
        note: "Yarım düzeltme 8. senaryoda doğru çalışan aramayı da bozdu: aranan artık iki ters bölü.");

    await report.MeasureAsync(
        "11) Ters bölüyle kaçışlandı + ESCAPE '\\', aranan = \"%\"",
        Expectation.Exactly(Basliklar.YuzdeIceren),
        () => SayAsync(
            db => DapperAsync(db, YaziContext.KacisliDesenSql, new { Desen = Desen.TersBoluyle(Basliklar.Yuzde) }),
            Basliklar.Yuzde));

    await report.MeasureAsync(
        $"12) Ters bölüyle kaçışlandı + ESCAPE '\\', aranan = \"{Basliklar.Temp}\"",
        Expectation.Exactly(Basliklar.TempIceren),
        () => SayAsync(
            db => DapperAsync(db, YaziContext.KacisliDesenSql, new { Desen = Desen.TersBoluyle(Basliklar.Temp) }),
            Basliklar.Temp));

    await report.MeasureAsync(
        "13) EF.Functions.Like(y.Baslik, desen, kacis), aranan = \"_\"",
        Expectation.Exactly(Basliklar.AltCizgiIceren),
        () => SayAsync(db => EfLike(db, Desen.TersBoluyle(Basliklar.AltCizgi), "\\"), Basliklar.AltCizgi));

    await report.MeasureAsync(
        "14) Köşeli parantezle kaçışlandı, aranan = \"[Authorize]\"",
        Expectation.Exactly(Basliklar.AuthorizeIceren),
        () => SayAsync(
            db => DapperAsync(db, YaziContext.DesenSql, new { Desen = Desen.KoseliParantezle(Basliklar.Authorize) }),
            Basliklar.Authorize),
        note: "'[' yerine '[[]' yazıldı; ESCAPE bildirmeye gerek kalmadan köşeli parantez düz karakter oldu.");

    return report.Print();
}
finally
{
    await using var db = new YaziContext(kurulum);
    await db.Database.ExecuteSqlRawAsync(YaziContext.KaldirSql);
}

async Task<int> SayAsync(Func<YaziContext, Task<List<int>>> ara, string? donenlerinIcerdigi = null)
{
    await using var db = new YaziContext(kurulum);
    var bulunan = (await ara(db)).Order().ToArray();

    if (donenlerinIcerdigi is not null && !bulunan.SequenceEqual(Basliklar.Iceren(yazilar, donenlerinIcerdigi)))
        throw new InvalidOperationException(
            $"Dönen satırlar '{donenlerinIcerdigi}' içeren başlıklarla birebir aynı olmalıydı.");

    return bulunan.Length;
}

static Task<List<int>> EfContains(YaziContext db, string aranan)
    => db.Yazilar.Where(y => y.Baslik.Contains(aranan)).Select(y => y.Id).ToListAsync();

static Task<List<int>> EfLike(YaziContext db, string desen, string? kacis = null)
    => kacis is null
        ? db.Yazilar.Where(y => EF.Functions.Like(y.Baslik, desen)).Select(y => y.Id).ToListAsync()
        : db.Yazilar.Where(y => EF.Functions.Like(y.Baslik, desen, kacis)).Select(y => y.Id).ToListAsync();

static async Task<List<int>> DapperAsync(YaziContext db, string sql, object parametreler)
    => (await db.Database.GetDbConnection().QueryAsync<int>(sql, parametreler)).ToList();
