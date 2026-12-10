using System.Reflection;
using FurkanTural_Labs_Application.Diagnostics;
using FurkanTural_Labs_Persistence.Registration;
using Lab_46_IndexSeek;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

var assembly = Assembly.GetExecutingAssembly();
await using var provider = await LabsHost.StartAsync(assembly);

var connectionString = LabsHost.BuildConfiguration(assembly)
    .GetConnectionString(PersistenceServiceRegistration.ConnectionName)!;
var kurulum = new DbContextOptionsBuilder<GunlukContext>()
    .UseSqlServer(connectionString)
    .AddInterceptors(new SonucBosaltici())
    .Options;

Veri.Dogrula();

var gunBasi = Veri.OrnekGun;
var gunSonu = gunBasi.AddDays(1);
var ayBasi = Veri.OrnekAy;
var aySonu = ayBasi.AddMonths(1);
var gundeki = Veri.Arasinda(gunBasi, gunSonu);
var aydaki = Veri.Arasinda(ayBasi, aySonu);

await KosAsync(GunlukContext.OlusturSql, GunlukContext.DoldurSql);

try
{
    var tablo = await YapiAsync(GunlukContext.BirincilAnahtar);

    var report = new LabReport(
        title: "Lab_46 — İndeks: tarih aralığı sorgusu kaç sayfa okuyor",
        claim: $"Tabloda {Veri.Toplam:N0} günlük kaydı var, her gün {Veri.GunlukKayit} kayıt. Kümelenmiş indeks Id " +
               $"üzerinde; tablo {tablo.YaprakSayfa:N0} veri sayfası, üst seviyelerle birlikte {tablo.TumSayfa:N0} sayfa ve " +
               $"{tablo.Derinlik} seviye. Sorgular kayıtları " +
               "tarih aralığıyla süzüyor. Ölçülen şey SQL Server'ın sorgu için okuduğu 8 KB'lık sayfa sayısı " +
               "(mantıksal okuma). Tarih sütununda indeks olması sorgunun onu kullanacağı anlamına gelmiyor.",
        metric: "Okuma");

    await report.MeasureAsync(
        $"1) İndeks yok — bir gün ({gundeki} satır), bütün sütunlar",
        Tarama(tablo),
        () => OkuAsync(1, db => Aralik(db, gunBasi, gunSonu), gundeki),
        note: "Tarih sırasına göre bir yapı yok; 100 satır için kümelenmiş indeksin bütün sayfaları okundu.");

    await KosAsync(GunlukContext.TarihIndeksiSql);
    var tarihIndeksi = await YapiAsync(GunlukContext.TarihIndeksi);

    await report.MeasureAsync(
        "2) Tarih indeksi — bir gün, bütün sütunlar",
        AramaVeErisim(tarihIndeksi, tablo, gundeki),
        () => OkuAsync(2, db => Aralik(db, gunBasi, gunSonu), gundeki),
        note: $"İndekste arama, sonra her satır için kümelenmiş indekste bir erişim: {gundeki} × {tablo.Derinlik} sayfa. " +
              "Kalan birkaç okuma, SQL Server'ın sıradaki erişimlerin sayfalarını önceden okumasından " +
              "(WITH UNORDERED PREFETCH) geliyor.");

    await report.MeasureAsync(
        $"3) Tarih indeksi — bir ay ({aydaki:N0} satır), bütün sütunlar",
        Tarama(tablo),
        () => OkuAsync(3, db => Aralik(db, ayBasi, aySonu), aydaki),
        note: $"{aydaki:N0} erişim {aydaki * tablo.Derinlik:N0} sayfa ederdi; tablonun tamamı {tablo.TumSayfa:N0} sayfa. " +
              "İyileştirici indeksi bırakıp taramayı seçti.");

    await report.MeasureAsync(
        "4) Tarih indeksi — bir ay, yalnızca Tarih ve Seviye",
        Tarama(tablo),
        () => OkuAsync(4, db => AralikOzet(db, ayBasi, aySonu), aydaki),
        note: "Seviye indekste yok; projeksiyon erişimi kaldırmadı, sonuç 3 ile aynı.");

    await KosAsync(GunlukContext.TarihIndeksiniKaldirSql, GunlukContext.KapsayanIndeksSql);
    var kapsayan = await YapiAsync(GunlukContext.KapsayanIndeks);

    await report.MeasureAsync(
        "5) Tarih + INCLUDE (Seviye) — bir ay, yalnızca Tarih ve Seviye",
        AralikOkumasi(kapsayan, aydaki, aydaki),
        () => OkuAsync(5, db => AralikOzet(db, ayBasi, aySonu), aydaki),
        note: $"Sorgunun istediği her şey indekste; yalnızca ayın yaprak sayfaları okundu. İndeksin tamamı " +
              $"{kapsayan.YaprakSayfa:N0} yaprak sayfa.");

    await report.MeasureAsync(
        "6) Tarih + INCLUDE (Seviye) — bir ay, bütün sütunlar",
        Tarama(tablo),
        () => OkuAsync(6, db => Aralik(db, ayBasi, aySonu), aydaki),
        note: "Kapsayan indeks yalnızca kendi sütunlarını isteyen sorguyu kapsar.");

    await report.MeasureAsync(
        "7) Tarih + INCLUDE (Seviye) — Tarih.Year ve Tarih.Month ile aynı ay",
        Tarama(kapsayan),
        () => OkuAsync(7, db => YilAy(db, ayBasi.Year, ayBasi.Month), aydaki),
        note: "DATEPART sütunun kendisine uygulandı; arama yapılamadı, indeksin bütün sayfaları okundu.");

    await report.MeasureAsync(
        "8) Tarih + INCLUDE (Seviye) — Tarih.Date ile aynı ay",
        AralikOkumasi(kapsayan, aydaki, aydaki + 2 * Veri.GunlukKayit),
        () => OkuAsync(8, db => TarihKismi(db, ayBasi, aySonu), aydaki),
        note: "EF Core parametreyi datetime2 gönderdi. SQL Server tür farkını ve CONVERT(date, ...) dönüşümünü " +
              "aşan bir aralık hesapladı (GetRangeWithMismatchedTypes, GetRangeThroughConvert) ve yine arama yaptı.");

    await report.MeasureAsync(
        "9) Tarih + INCLUDE (Seviye) — DateOnly.FromDateTime ile aynı ay",
        AralikOkumasi(kapsayan, aydaki, aydaki + 2 * Veri.GunlukKayit),
        () => OkuAsync(9, db => GunKismi(db, DateOnly.FromDateTime(ayBasi), DateOnly.FromDateTime(aySonu)), aydaki),
        note: "Sütun da parametre de date: SQL Server CAST(... AS date) içinden aralık hesaplayıp arama yaptı.");

    return report.Print();
}
finally
{
    await KosAsync(GunlukContext.KaldirSql);
}

async Task KosAsync(params string[] komutlar)
{
    await using var db = new GunlukContext(kurulum);
    db.Database.SetCommandTimeout(TimeSpan.FromMinutes(2));
    foreach (var komut in komutlar)
        await db.Database.ExecuteSqlRawAsync(komut);
}

async Task<IndeksYapisi> YapiAsync(string indeks)
{
    await using var db = new GunlukContext(kurulum);
    return await db.Database.SqlQuery<IndeksYapisi>(GunlukContext.YapiSql(indeks)).SingleAsync();
}

async Task<int> OkuAsync<T>(int senaryo, Func<GunlukContext, IQueryable<T>> sorgu, int beklenenSatir) where T : class
{
    await using var db = new GunlukContext(kurulum);
    var (okuma, satirlar) = await OkumaSayaci.OlcAsync(
        db, GunlukContext.Tablo, () => sorgu(db).AsNoTracking().TagWith($"Lab_46 #{senaryo}").ToListAsync());

    if (satirlar.Count != beklenenSatir)
        throw new InvalidOperationException($"{senaryo}. senaryo {beklenenSatir} satır döndürmeliydi, {satirlar.Count} döndü.");

    return okuma;
}

static IQueryable<Gunluk> Aralik(GunlukContext db, DateTime baslangic, DateTime bitis)
    => db.Gunlukler.Where(g => g.Tarih >= baslangic && g.Tarih < bitis);

static IQueryable<TarihSeviye> AralikOzet(GunlukContext db, DateTime baslangic, DateTime bitis)
    => Aralik(db, baslangic, bitis).Select(g => new TarihSeviye(g.Tarih, g.Seviye));

static IQueryable<TarihSeviye> YilAy(GunlukContext db, int yil, int ay)
    => db.Gunlukler.Where(g => g.Tarih.Year == yil && g.Tarih.Month == ay).Select(g => new TarihSeviye(g.Tarih, g.Seviye));

static IQueryable<TarihSeviye> TarihKismi(GunlukContext db, DateTime baslangic, DateTime bitis)
    => db.Gunlukler.Where(g => g.Tarih.Date >= baslangic && g.Tarih.Date < bitis)
        .Select(g => new TarihSeviye(g.Tarih, g.Seviye));

static IQueryable<TarihSeviye> GunKismi(GunlukContext db, DateOnly baslangic, DateOnly bitis)
    => db.Gunlukler.Where(g => DateOnly.FromDateTime(g.Tarih) >= baslangic && DateOnly.FromDateTime(g.Tarih) < bitis)
        .Select(g => new TarihSeviye(g.Tarih, g.Seviye));

static Expectation Tarama(IndeksYapisi indeks)
    => Expectation.Between(indeks.TumSayfa, indeks.TumSayfa + 2);

static Expectation AramaVeErisim(IndeksYapisi indeks, IndeksYapisi tablo, int erisim)
    => Expectation.Between(erisim * tablo.Derinlik + indeks.Derinlik, erisim * (tablo.Derinlik + 1) + indeks.Derinlik + 1);

static Expectation AralikOkumasi(IndeksYapisi indeks, int enAzSatir, int enCokSatir)
{
    var enAz = (int)Math.Ceiling((double)enAzSatir * indeks.YaprakSayfa / Veri.Toplam);
    var enCok = (int)Math.Ceiling((double)enCokSatir * indeks.YaprakSayfa / Veri.Toplam);
    return Expectation.Between(indeks.Derinlik - 2 + enAz, indeks.Derinlik + enCok + 1);
}

public sealed record TarihSeviye(DateTime Tarih, string Seviye);
