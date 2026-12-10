using System.Reflection;
using FurkanTural_Labs_Application.Diagnostics;
using FurkanTural_Labs_Persistence.Registration;
using Lab_46_QueryFilterIndex;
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

const int sayfaBoyutu = 20;
var ayBasi = Veri.OrnekAy;
var aySonu = ayBasi.AddMonths(1);
var aydakiCanli = Veri.Arasinda(ayBasi, aySonu, silinenlerDahil: false);
var aydakiTum = Veri.Arasinda(ayBasi, aySonu, silinenlerDahil: true);
var sonSayfa = Veri.SonCanlilar(sayfaBoyutu);
var incelenen = Veri.SonCanlilarIcinIncelenen(sayfaBoyutu);

await KosAsync(GunlukContext.OlusturSql, GunlukContext.DoldurSql);

try
{
    var tablo = await YapiAsync(GunlukContext.BirincilAnahtar);

    var report = new LabReport(
        title: "Lab_46 — Küresel süzgeç ve indeks: sorgu kaç sayfa okuyor",
        claim: $"Tabloda {Veri.Toplam:N0} günlük kaydı var, her gün {Veri.GunlukKayit} kayıt; her {Veri.SilinmeAraligi}. kayıt " +
               $"silinmiş, {Veri.Canli:N0} kayıt canlı. Varlığın küresel sorgu süzgeci her sorguya IsDeleted = 0 AND " +
               $"IsActive = 1 ekliyor. Tablo üst seviyelerle birlikte {tablo.TumSayfa:N0} sayfa. Ölçülen şey SQL Server'ın " +
               "sorgu için okuduğu 8 KB'lık sayfa sayısı (mantıksal okuma).",
        metric: "Okuma");

    await report.MeasureAsync(
        $"1) İndeks yok — tarihe göre ilk sayfa ({sayfaBoyutu} kayıt), bütün sütunlar",
        Expectation.AtLeast(tablo.TumSayfa),
        () => OkuAsync(1, db => IlkSayfa(db, 0, sayfaBoyutu), SonSayfaDogru),
        note: $"{sayfaBoyutu} kayıt için bütün tablo okundu ve tarihe göre sıralandı. Sıralama paralel bir planla koştu; " +
              "iş parçacıkları sayfaları paylaşırken üst seviyeleri yeniden okudu. Fazlalık çekirdek sayısına bağlı.");

    await KosAsync(GunlukContext.TarihIndeksiSql);
    var tarihIndeksi = await YapiAsync(GunlukContext.TarihIndeksi);

    await report.MeasureAsync(
        "2) Tarih indeksi — tarihe göre ilk sayfa, bütün sütunlar",
        AramaVeErisim(tarihIndeksi, tablo, incelenen),
        () => OkuAsync(2, db => IlkSayfa(db, 0, sayfaBoyutu), SonSayfaDogru),
        note: $"İndeks sondan geriye okundu; {incelenen} kaydın her biri için kümelenmiş indekse bir erişim. " +
              $"{incelenen - sayfaBoyutu} kayıt silinmiş çıktı; bunu görmek için de erişim gerekti.");

    await KosAsync(GunlukContext.KaldirIndeksSql(GunlukContext.TarihIndeksi), GunlukContext.KapsayanIndeksSql);
    var kapsayan = await YapiAsync(GunlukContext.KapsayanIndeks);

    await report.MeasureAsync(
        $"3) Tarih + INCLUDE (Seviye) — bir ay, Tarih ve Seviye ({aydakiCanli:N0} canlı satır)",
        Tarama(tablo),
        () => OkuAsync(3, db => AyOzeti(db, ayBasi, aySonu), SatirSayisi<TarihSeviye>(aydakiCanli)),
        note: "Sorgu yalnızca Tarih ve Seviye istedi ama süzgeç IsDeleted ve IsActive'i de istedi; ikisi indekste yok. " +
              $"{aydakiTum:N0} erişim yerine bütün tablo tarandı.");

    await report.MeasureAsync(
        "4) Tarih + INCLUDE (Seviye) — bir ay, IgnoreQueryFilters()",
        AralikOkumasi(kapsayan, aydakiTum),
        () => OkuAsync(4, db => AyOzeti(db, ayBasi, aySonu).IgnoreQueryFilters(), SatirSayisi<TarihSeviye>(aydakiTum)),
        note: $"İndeks kapsadı ama sonuç yanlış: {aydakiTum - aydakiCanli} silinmiş kayıt da geldi.");

    await KosAsync(GunlukContext.KaldirIndeksSql(GunlukContext.KapsayanIndeks), GunlukContext.GenisIndeksSql);
    var genis = await YapiAsync(GunlukContext.GenisIndeks);

    await report.MeasureAsync(
        "5) Tarih + INCLUDE (Seviye, IsDeleted, IsActive) — bir ay",
        AralikOkumasi(genis, aydakiTum),
        () => OkuAsync(5, db => AyOzeti(db, ayBasi, aySonu), SatirSayisi<TarihSeviye>(aydakiCanli)),
        note: "Süzgeç sütunları indekste; ayın bütün girdileri okundu, silinmişler indeksin içinde elendi.");

    await KosAsync(GunlukContext.KaldirIndeksSql(GunlukContext.GenisIndeks), GunlukContext.SuzulmusIndeksSql);
    var suzulmus = await YapiAsync(GunlukContext.SuzulmusIndeks);

    await report.MeasureAsync(
        "6) Tarih + INCLUDE (Seviye) WHERE IsDeleted = 0 AND IsActive = 1 — bir ay",
        AralikOkumasi(suzulmus, aydakiCanli),
        () => OkuAsync(6, db => AyOzeti(db, ayBasi, aySonu), SatirSayisi<TarihSeviye>(aydakiCanli)),
        note: $"Süzülmüş indekste yalnızca canlı kayıtlar var ({suzulmus.Kayit:N0} girdi); süzgecin koşulu indeksin " +
              "koşuluyla eşleşti.");

    return report.Print();
}
finally
{
    await KosAsync(GunlukContext.KaldirSql);
}

void SonSayfaDogru(List<Gunluk> satirlar)
{
    if (!satirlar.Select(g => g.Id).SequenceEqual(sonSayfa))
        throw new InvalidOperationException("İlk sayfa en yeni canlı kayıtları tarih sırasıyla döndürmeliydi.");
}

static Action<List<T>> SatirSayisi<T>(int beklenen)
    => satirlar =>
    {
        if (satirlar.Count != beklenen)
            throw new InvalidOperationException($"{beklenen} satır dönmeliydi, {satirlar.Count} döndü.");
    };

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

async Task<int> OkuAsync<T>(int senaryo, Func<GunlukContext, IQueryable<T>> sorgu, Action<List<T>> dogrula)
    where T : class
{
    await using var db = new GunlukContext(kurulum);
    var (okuma, satirlar) = await OkumaSayaci.OlcAsync(
        db, GunlukContext.Tablo, () => sorgu(db).AsNoTracking().TagWith($"Lab_46 #{senaryo}").ToListAsync());

    dogrula(satirlar);
    return okuma;
}

static IQueryable<Gunluk> IlkSayfa(GunlukContext db, int atla, int boyut)
    => db.Gunlukler.OrderByDescending(g => g.Tarih).Skip(atla).Take(boyut);

static IQueryable<TarihSeviye> AyOzeti(GunlukContext db, DateTime baslangic, DateTime bitis)
    => db.Gunlukler.Where(g => g.Tarih >= baslangic && g.Tarih < bitis).Select(g => new TarihSeviye(g.Tarih, g.Seviye));

static Expectation Tarama(IndeksYapisi indeks)
    => Expectation.Between(indeks.TumSayfa, indeks.TumSayfa + 2);

static Expectation AramaVeErisim(IndeksYapisi indeks, IndeksYapisi tablo, int erisim)
    => Expectation.Between(erisim * tablo.Derinlik + indeks.Derinlik, erisim * (tablo.Derinlik + 1) + indeks.Derinlik + 1);

static Expectation AralikOkumasi(IndeksYapisi indeks, int girdi)
{
    var yaprak = (int)Math.Ceiling((double)girdi * indeks.YaprakSayfa / indeks.Kayit);
    return Expectation.Between(indeks.Derinlik - 2 + yaprak, indeks.Derinlik + yaprak + 1);
}

public sealed record TarihSeviye(DateTime Tarih, string Seviye);
