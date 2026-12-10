using System.Reflection;
using Dapper;
using FurkanTural_Labs_Application.Diagnostics;
using FurkanTural_Labs_Persistence.Registration;
using Lab_44_ProjectionBytes;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

const int YaziSayisi = 100;
const int SayfaBoyu = 12;
const int KartBasinaEnFazla = 1_000;

var icerikBayti = SayfaBoyu * Metin.IcerikUzunlugu * sizeof(char);
var tumSatir = Expectation.Between(icerikBayti, icerikBayti + SayfaBoyu * KartBasinaEnFazla);
var yalnizKart = Expectation.AtMost(SayfaBoyu * KartBasinaEnFazla);

var assembly = Assembly.GetExecutingAssembly();
await using var provider = await LabsHost.StartAsync(assembly);

var connectionString = LabsHost.BuildConfiguration(assembly)
    .GetConnectionString(PersistenceServiceRegistration.ConnectionName)!;
var kurulum = new DbContextOptionsBuilder<YaziContext>().UseSqlServer(connectionString).Options;

var yazilar = Enumerable.Range(1, YaziSayisi).Select(Yazi.Olustur).ToList();
var beklenen = yazilar
    .OrderByDescending(y => y.Id)
    .Take(SayfaBoyu)
    .Select(y => y.ToListeKarti())
    .ToList();

await using (var db = new YaziContext(kurulum))
{
    await db.Database.ExecuteSqlRawAsync(YaziContext.OlusturSql);
    db.Yazilar.AddRange(yazilar);
    await db.SaveChangesAsync();
}

try
{
    var report = new LabReport(
        title: "Lab_44 — Projeksiyon: 12 kartlık liste sayfası için SQL Server'dan kaç bayt geliyor",
        claim: $"Tabloda {YaziSayisi} yazı var; her yazının içeriği {Metin.IcerikUzunlugu:N0} karakter ve nvarchar(max) " +
               $"sütununda. Liste sayfası en yeni {SayfaBoyu} yazıyı kart olarak gösteriyor: başlık, slug, tarih, en fazla " +
               $"{Metin.OzetUzunlugu} karakterlik düz metin özet ve okuma süresi. Senaryolar aynı kartları farklı " +
               "sorgularla kuruyor. Ölçülen şey sorgunun SQL Server'dan bağlantıya getirdiği bayt.",
        metric: "Alınan bayt");

    await report.MeasureAsync(
        "1) Varlık olarak oku, kartı bellekte kur",
        tumSatir,
        () => OlcAsync(async db => (await db.Yazilar
                .OrderByDescending(y => y.Id)
                .Take(SayfaBoyu)
                .ToListAsync())
            .Select(y => y.ToListeKarti())
            .ToList()),
        note: "Bütün sütunlar geldi; 12 içeriğin tamamı ağdan geçti, kartlar bellekte kuruldu.");

    await report.MeasureAsync(
        "2) Aynısı, AsNoTracking",
        tumSatir,
        () => OlcAsync(async db => (await db.Yazilar
                .AsNoTracking()
                .OrderByDescending(y => y.Id)
                .Take(SayfaBoyu)
                .ToListAsync())
            .Select(y => y.ToListeKarti())
            .ToList()),
        note: "İzleme kapandı, SQL aynı kaldı: getirilen sütunlar değişmediği için bayt da değişmedi.");

    await report.MeasureAsync(
        "3) Select(y => y.ToListeKarti())",
        tumSatir,
        () => OlcAsync(db => db.Yazilar
            .OrderByDescending(y => y.Id)
            .Take(SayfaBoyu)
            .Select(y => y.ToListeKarti())
            .ToListAsync()),
        note: "Projeksiyon yazıldı ama metot varlığın tamamını alıyor; EF Core metodun içini göremediği için bütün " +
              "sütunları getirdi.");

    await report.MeasureAsync(
        "4) Select(new ListeKarti { Ozet = Ozetle(y.Icerik) })",
        tumSatir,
        () => OlcAsync(db => db.Yazilar
            .OrderByDescending(y => y.Id)
            .Take(SayfaBoyu)
            .Select(y => new ListeKarti
            {
                Id = y.Id,
                Baslik = y.Baslik,
                Slug = y.Slug,
                Ozet = Metin.Ozetle(y.Icerik),
                Dakika = Metin.Dakika(Metin.KelimeSay(y.Icerik)),
                Tarih = y.OlusturmaTarihi,
            })
            .ToListAsync()),
        note: "Sütunlar tek tek seçildi; ama özet ve okuma süresi C# metodunda hesaplandığı için içerik sütunu " +
              "olduğu gibi geldi.");

    await report.MeasureAsync(
        "5) Select(... Ozet = y.Icerik.Substring(0, 160))",
        yalnizKart,
        () => OlcAsync(db => db.Yazilar
                .OrderByDescending(y => y.Id)
                .Take(SayfaBoyu)
                .Select(y => new ListeKarti
                {
                    Id = y.Id,
                    Baslik = y.Baslik,
                    Slug = y.Slug,
                    Ozet = y.Icerik.Substring(0, Metin.OzetUzunlugu),
                    Dakika = 0,
                    Tarih = y.OlusturmaTarihi,
                })
                .ToListAsync(),
            HamOzetDenetle),
        note: "Kesme SQL'de yapıldı ve bayt düştü; ama 12 özetin 12'si ham Markdown taşıyor, okuma süresi ise " +
              "hesaplanamadı.");

    await report.MeasureAsync(
        "6) Select(... Ozet = y.Ozet, KelimeSayisi) — yazarken saklandı",
        yalnizKart,
        () => OlcAsync(db => db.Yazilar
            .OrderByDescending(y => y.Id)
            .Take(SayfaBoyu)
            .Select(y => new ListeKarti
            {
                Id = y.Id,
                Baslik = y.Baslik,
                Slug = y.Slug,
                Ozet = y.Ozet,
                Dakika = Metin.Dakika(y.KelimeSayisi),
                Tarih = y.OlusturmaTarihi,
            })
            .ToListAsync()),
        note: "Özet ve kelime sayısı yazı kaydedilirken hesaplanıp sütuna yazıldı. Kart doğru, içerik hiç gelmedi.");

    await report.MeasureAsync(
        "7) Dapper SELECT *, içeriksiz sınıfa",
        tumSatir,
        () => OlcAsync(async db => (await db.Database.GetDbConnection()
                .QueryAsync<KartSatiri>(YaziContext.TumSutunlarSql, new { Boyut = SayfaBoyu }))
            .Select(s => s.ToListeKarti())
            .ToList()),
        note: "Eşlenen sınıfta Icerik özelliği yok; Dapper sütunu okudu ve attı. İçerik yine ağdan geçti.");

    await report.MeasureAsync(
        "8) Dapper, sütun listesiyle",
        yalnizKart,
        () => OlcAsync(async db => (await db.Database.GetDbConnection()
                .QueryAsync<KartSatiri>(YaziContext.KartSutunlariSql, new { Boyut = SayfaBoyu }))
            .Select(s => s.ToListeKarti())
            .ToList()),
        note: "SQL yalnızca kartın sütunlarını istedi.");

    return report.Print();
}
finally
{
    await using var db = new YaziContext(kurulum);
    await db.Database.ExecuteSqlRawAsync(YaziContext.KaldirSql);
}

async Task<int> OlcAsync(Func<YaziContext, Task<List<ListeKarti>>> oku, Action<List<ListeKarti>>? denetle = null)
{
    await using var db = new YaziContext(kurulum);
    await db.Database.OpenConnectionAsync();
    var baglanti = (SqlConnection)db.Database.GetDbConnection();

    await db.Database.ExecuteSqlRawAsync("SELECT 1");
    baglanti.StatisticsEnabled = true;
    baglanti.ResetStatistics();

    var kartlar = await oku(db);

    var alinan = (long)baglanti.RetrieveStatistics()["BytesReceived"]!;
    baglanti.StatisticsEnabled = false;

    (denetle ?? AyniKartlarDenetle)(kartlar);
    return checked((int)alinan);
}

void AyniKartlarDenetle(List<ListeKarti> kartlar)
{
    if (!kartlar.SequenceEqual(beklenen))
        throw new InvalidOperationException($"Sorgu beklenen {SayfaBoyu} kartı üretmedi.");
}

void HamOzetDenetle(List<ListeKarti> kartlar)
{
    if (!kartlar.Select(k => k.Id).SequenceEqual(beklenen.Select(k => k.Id)))
        throw new InvalidOperationException("Sorgu beklenen yazıları getirmedi.");

    var hamMarkdown = kartlar.Count(k => k.Ozet.IndexOfAny(['`', '#', '*']) >= 0);
    if (hamMarkdown != SayfaBoyu)
        throw new InvalidOperationException($"{hamMarkdown} özette Markdown işareti var, {SayfaBoyu} bekleniyordu.");

    if (kartlar.Any(k => k.Dakika != 0))
        throw new InvalidOperationException("SQL'de kesilen özette okuma süresi hesaplanmamalıydı.");
}
