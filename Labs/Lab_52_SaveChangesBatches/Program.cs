using System.Reflection;
using FurkanTural_Labs_Application.Diagnostics;
using FurkanTural_Labs_Persistence.Registration;
using Lab_52_SaveChangesBatches;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

const int N = 100;

var assembly = Assembly.GetExecutingAssembly();
await using var provider = await LabsHost.StartAsync(assembly);

var connectionString = LabsHost.BuildConfiguration(assembly)
    .GetConnectionString(PersistenceServiceRegistration.ConnectionName)!;

var sayac = new KomutSayaci();
var varsayilan = Secenekler(maxBatchSize: null);
var bin = Secenekler(maxBatchSize: 1000);

await KosAsync(SiparisContext.OlusturSql);

try
{
    var report = new LabReport(
        title: "Lab_52 — SaveChanges gruplaması: 100 satırı yazmak için veritabanına kaç komut gitti",
        claim: "Her senaryo kendi SQL Server tablolarına 100 satır yazıyor ya da 100 satırı güncelliyor. Sipariş satırı " +
               "4, geniş satır 31 sütun yazıyor. Değişen yalnızca SaveChanges'in çağrılış biçimi ve MaxBatchSize ayarı. " +
               "Ölçülen şey, yazma sırasında veritabanına giden komut; bir interceptor her komutu ve parametre sayısını kaydediyor.",
        metric: "Komut");

    await report.MeasureAsync(
        "1) Her satırdan sonra SaveChanges",
        Expectation.Exactly(N),
        () => SiparisEkleAsync(varsayilan, herSatirdaKaydet: true, kalemli: false, Tekrar(4, N)),
        note: "Her SaveChanges tek bir INSERT gönderdi.");

    await report.MeasureAsync(
        "2) 100 satır, tek SaveChanges",
        Expectation.Exactly(3),
        () => SiparisEkleAsync(varsayilan, herSatirdaKaydet: false, kalemli: false, [168, 168, 64]),
        note: "SQL Server sağlayıcısının varsayılan grup sınırı 42 komut: 42 + 42 + 16.");

    await report.MeasureAsync(
        "3) 100 satır, tek SaveChanges, MaxBatchSize(1000)",
        Expectation.Exactly(1),
        () => SiparisEkleAsync(bin, herSatirdaKaydet: false, kalemli: false, [400]),
        note: "100 satır × 4 parametre = 400; sınırın altında kaldı ve tek komut gitti.");

    await report.MeasureAsync(
        "4) 31 sütunlu 100 satır, tek SaveChanges",
        Expectation.Exactly(3),
        () => GenisEkleAsync(varsayilan, [1302, 1302, 496]),
        note: "Grup sınırı yine 42; geniş satır komut sayısını değiştirmedi, komut başına parametreyi büyüttü.");

    await report.MeasureAsync(
        "5) 31 sütunlu 100 satır, tek SaveChanges, MaxBatchSize(1000)",
        Expectation.Exactly(2),
        () => GenisEkleAsync(bin, [2077, 1023]),
        note: "SQL Server bir komutta 2.100 parametre kabul ediyor, EF Core 2.098'de kesiyor: 67 satır × 31 = 2.077, " +
              "68. satır sınırı aşardı. 67 + 33.");

    await report.MeasureAsync(
        "6) 100 sipariş + her birine 1 kalem, tek SaveChanges",
        Expectation.Exactly(6),
        () => SiparisEkleAsync(varsayilan, herSatirdaKaydet: false, kalemli: true, [168, 168, 64, 126, 126, 48]),
        note: "Kalemler siparişin veritabanında üretilen Id'sine bağlı; EF Core onları ayrı bir komut kümesine koydu. " +
              "Siparişler 3, kalemler 3 komut.");

    await report.MeasureAsync(
        "7) 100 izlenen siparişte tek sütun değişti, tek SaveChanges",
        Expectation.Exactly(3),
        () => SiparisGuncelleAsync(varsayilan, [84, 84, 32]),
        note: "Her UPDATE 2 parametre taşıdı: değişen sütun ve anahtar. Grup sınırı 42.");

    await report.MeasureAsync(
        "8) 31 sütunlu 100 izlenen satırda tek sütun değişti, MaxBatchSize(1000)",
        Expectation.Exactly(1),
        () => GenisGuncelleAsync(bin, butunSutunlar: false, [200]),
        note: "Değişiklik izleyicisi yalnızca değişen sütunu yazdı: 100 × 2 = 200 parametre, tek komut.");

    await report.MeasureAsync(
        "9) 31 sütunlu 100 izlenmeyen satır, UpdateRange, MaxBatchSize(1000)",
        Expectation.Exactly(2),
        () => GenisGuncelleAsync(bin, butunSutunlar: true, [2080, 1120]),
        note: "Update bütün sütunları değişmiş saydı: satır başına 31 + 1 = 32 parametre. 65 × 32 = 2.080; 65 + 35.");

    return report.Print();
}
finally
{
    await KosAsync(SiparisContext.KaldirSql);
}

DbContextOptions<SiparisContext> Secenekler(int? maxBatchSize)
    => new DbContextOptionsBuilder<SiparisContext>()
        .UseSqlServer(connectionString, o =>
        {
            if (maxBatchSize is int boyut)
                o.MaxBatchSize(boyut);
        })
        .AddInterceptors(sayac)
        .Options;

async Task KosAsync(string komut)
{
    await using var db = new SiparisContext(varsayilan);
    await db.Database.ExecuteSqlRawAsync(komut);
}

async Task<int> SiparisEkleAsync(DbContextOptions<SiparisContext> secenek, bool herSatirdaKaydet, bool kalemli, int[] beklenen)
{
    var parti = Guid.NewGuid();
    await using (var db = new SiparisContext(secenek))
    {
        sayac.Baslat();
        for (var i = 0; i < N; i++)
        {
            var siparis = new Siparis { Parti = parti, Musteri = $"Müşteri {i}", Tutar = i, Durum = 0 };
            if (kalemli)
                siparis.Kalemler.Add(new Kalem { Urun = $"Ürün {i}", Adet = 1 });

            db.Add(siparis);
            if (herSatirdaKaydet)
                await db.SaveChangesAsync();
        }

        if (!herSatirdaKaydet)
            await db.SaveChangesAsync();
        sayac.Durdur();
    }

    var komut = ParametreleriDenetle(beklenen);

    await using var kontrol = new SiparisContext(varsayilan);
    var siparisler = await kontrol.Set<Siparis>().CountAsync(s => s.Parti == parti);
    var kalemler = await kontrol.Set<Kalem>()
        .CountAsync(k => kontrol.Set<Siparis>().Any(s => s.Id == k.SiparisId && s.Parti == parti));
    if (siparisler != N || kalemler != (kalemli ? N : 0))
        throw new InvalidOperationException($"Tabloda {siparisler} sipariş ve {kalemler} kalem var.");

    return komut;
}

async Task<int> GenisEkleAsync(DbContextOptions<SiparisContext> secenek, int[] beklenen)
{
    var parti = Guid.NewGuid();
    await using (var db = new SiparisContext(secenek))
    {
        db.AddRange(Enumerable.Range(0, N).Select(i => Genis(parti, i)));
        sayac.Baslat();
        await db.SaveChangesAsync();
        sayac.Durdur();
    }

    var komut = ParametreleriDenetle(beklenen);

    await using var kontrol = new SiparisContext(varsayilan);
    var satir = await kontrol.Set<GenisSatir>().CountAsync(s => s.Parti == parti);
    if (satir != N)
        throw new InvalidOperationException($"Tabloda {satir} geniş satır var.");

    return komut;
}

async Task<int> SiparisGuncelleAsync(DbContextOptions<SiparisContext> secenek, int[] beklenen)
{
    var parti = Guid.NewGuid();
    await using (var hazirlik = new SiparisContext(varsayilan))
    {
        hazirlik.AddRange(Enumerable.Range(0, N).Select(i => new Siparis { Parti = parti, Musteri = $"Müşteri {i}", Tutar = i }));
        await hazirlik.SaveChangesAsync();
    }

    await using (var db = new SiparisContext(secenek))
    {
        var siparisler = await db.Set<Siparis>().Where(s => s.Parti == parti).ToListAsync();
        foreach (var siparis in siparisler)
            siparis.Durum = 1;

        sayac.Baslat();
        await db.SaveChangesAsync();
        sayac.Durdur();
    }

    var komut = ParametreleriDenetle(beklenen);

    await using var kontrol = new SiparisContext(varsayilan);
    var guncel = await kontrol.Set<Siparis>().CountAsync(s => s.Parti == parti && s.Durum == 1);
    if (guncel != N)
        throw new InvalidOperationException($"{guncel} sipariş güncellendi.");

    return komut;
}

async Task<int> GenisGuncelleAsync(DbContextOptions<SiparisContext> secenek, bool butunSutunlar, int[] beklenen)
{
    var parti = Guid.NewGuid();
    await using (var hazirlik = new SiparisContext(varsayilan))
    {
        hazirlik.AddRange(Enumerable.Range(0, N).Select(i => Genis(parti, i)));
        await hazirlik.SaveChangesAsync();
    }

    await using (var db = new SiparisContext(secenek))
    {
        List<GenisSatir> satirlar;
        if (butunSutunlar)
        {
            await using (var okuma = new SiparisContext(varsayilan))
                satirlar = await okuma.Set<GenisSatir>().AsNoTracking().Where(s => s.Parti == parti).ToListAsync();

            foreach (var satir in satirlar)
                satir.A01 = -1;
            db.UpdateRange(satirlar);
        }
        else
        {
            satirlar = await db.Set<GenisSatir>().Where(s => s.Parti == parti).ToListAsync();
            foreach (var satir in satirlar)
                satir.A01 = -1;
        }

        sayac.Baslat();
        await db.SaveChangesAsync();
        sayac.Durdur();
    }

    var komut = ParametreleriDenetle(beklenen);

    await using var kontrol = new SiparisContext(varsayilan);
    var guncel = await kontrol.Set<GenisSatir>().CountAsync(s => s.Parti == parti && s.A01 == -1);
    if (guncel != N)
        throw new InvalidOperationException($"{guncel} geniş satır güncellendi.");

    return komut;
}

int ParametreleriDenetle(int[] beklenen)
{
    var gercek = sayac.Parametreler.ToArray();
    if (!gercek.SequenceEqual(beklenen))
        throw new InvalidOperationException(
            $"Komutların parametre sayıları [{string.Join(", ", gercek)}], beklenen [{string.Join(", ", beklenen)}].");

    return gercek.Length;
}

static int[] Tekrar(int deger, int adet) => Enumerable.Repeat(deger, adet).ToArray();

static GenisSatir Genis(Guid parti, int i) => new()
{
    Parti = parti,
    A01 = i, A02 = i, A03 = i, A04 = i, A05 = i, A06 = i, A07 = i, A08 = i, A09 = i, A10 = i,
    A11 = i, A12 = i, A13 = i, A14 = i, A15 = i, A16 = i, A17 = i, A18 = i, A19 = i, A20 = i,
    A21 = i, A22 = i, A23 = i, A24 = i, A25 = i, A26 = i, A27 = i, A28 = i, A29 = i, A30 = i
};
