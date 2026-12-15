using System.Reflection;
using FurkanTural_Labs_Application.Diagnostics;
using FurkanTural_Labs_Persistence.Registration;
using Lab_59_GuidKeyPages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

const int SatirSayisi = 10_000;

var assembly = Assembly.GetExecutingAssembly();
await using var provider = await LabsHost.StartAsync(assembly);

var connectionString = LabsHost.BuildConfiguration(assembly)
    .GetConnectionString(PersistenceServiceRegistration.ConnectionName)!;
var istemciKurulumu = new DbContextOptionsBuilder<IstemciContext>().UseSqlServer(connectionString).Options;
var sunucuKurulumu = new DbContextOptionsBuilder<SunucuContext>().UseSqlServer(connectionString).Options;

var siraliSayfa = (SatirSayisi + Tablo.SayfaBasinaSatir - 1) / Tablo.SayfaBasinaSatir;
var sirali = Expectation.Exactly(siraliSayfa);
var dagilmis = Expectation.Between(siraliSayfa * 13 / 10, siraliSayfa * 16 / 10);
var baslangic = new DateTimeOffset(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);

await KarsilastirmayiDogrulaAsync();

try
{
    var report = new LabReport(
        title: "Lab_59 — Guid anahtar: 10.000 eklemeden sonra kümelenmiş indeks kaç yaprak sayfa tutuyor",
        claim: $"Tablonun birincil anahtarı kümelenmiş bir uniqueidentifier; her satır {Tablo.SatirBayti} bayt, bir sayfaya " +
               $"{Tablo.SayfaBasinaSatir} satır sığıyor. Her senaryo tabloyu sıfırdan kuruyor ve {SatirSayisi:N0} satırı " +
               "tek tek ekliyor: her satır için yeni bir DbContext, bir Add ve bir SaveChanges. Senaryolar yalnızca anahtarın " +
               "nereden geldiğinde ayrılıyor. Ölçülen şey kümelenmiş indeksin yaprak sayfa sayısı; anahtarlar SQL Server'ın " +
               "sırasıyla artıyorsa her sayfa dolup bir sonrakine geçiliyor, artmıyorsa sayfalar ortadan bölünüyor.",
        metric: "Sayfa");

    await report.MeasureAsync(
        "1) Id boş bırakıldı, EF Core üretti",
        sirali,
        () => OlcAsync(Kaynak.EfCore),
        note: "EF Core'un SQL Server için seçtiği SequentialGuidValueGenerator; anahtar Add anında, istemcide üretildi.");

    await report.MeasureAsync(
        "2) Id boş bırakıldı, NEWSEQUENTIALID() varsayılanı",
        sirali,
        () => OlcAsync(Kaynak.Sunucu),
        note: "Anahtar INSERT sırasında sunucuda üretildi ve OUTPUT ile geri okundu.");

    await report.MeasureAsync(
        "3) Kurucuda Guid.NewGuid()",
        dagilmis,
        () => OlcAsync(Kaynak.NewGuid));

    await report.MeasureAsync(
        "4) Kurucuda Guid.CreateVersion7()",
        dagilmis,
        () => OlcAsync(Kaynak.Version7),
        note: "Zaman damgası anahtarın başında; SQL Server ise karşılaştırmaya son 6 bayttan başlıyor.");

    await report.MeasureAsync(
        "5) Guid.CreateVersion7(an), an her satırda 1 ms ileri",
        dagilmis,
        () => OlcAsync(Kaynak.Version7ArtanAn),
        note: ".NET'in Guid karşılaştırması 10.000 anahtarı üretim sırasıyla dizdi; SQL Server'ın ORDER BY'ı dizmedi.");

    return report.Print();
}
finally
{
    await KosAsync(Tablo.KaldirSql);
}

async Task<int> OlcAsync(Kaynak kaynak)
{
    await KosAsync(Tablo.OlusturSql);

    var uretilen = new List<Guid>(SatirSayisi);

    for (var sira = 1; sira <= SatirSayisi; sira++)
    {
        var satir = new Satir
        {
            Sira = sira,
            Icerik = $"Satır {sira}",
            Id = kaynak switch
            {
                Kaynak.NewGuid => Guid.NewGuid(),
                Kaynak.Version7 => Guid.CreateVersion7(),
                Kaynak.Version7ArtanAn => Guid.CreateVersion7(baslangic.AddMilliseconds(sira)),
                _ => Guid.Empty
            }
        };

        await using SatirContext db = kaynak == Kaynak.Sunucu
            ? new SunucuContext(sunucuKurulumu)
            : new IstemciContext(istemciKurulumu);

        var girdi = db.Satirlar.Add(satir);
        var gecici = girdi.Property(x => x.Id).IsTemporary;

        if (kaynak == Kaynak.Sunucu && !gecici)
            throw new InvalidOperationException("NEWSEQUENTIALID senaryosunda EF Core anahtarı istemcide üretmemeliydi.");

        if (kaynak == Kaynak.EfCore && (gecici || satir.Id == Guid.Empty))
            throw new InvalidOperationException("EF Core anahtarı Add anında, kalıcı bir değer olarak üretmeliydi.");

        await db.SaveChangesAsync();

        if (satir.Id == Guid.Empty)
            throw new InvalidOperationException($"{kaynak}: {sira}. satırın anahtarı boş kaldı.");

        uretilen.Add(satir.Id);
    }

    await using (var db = new IstemciContext(istemciKurulumu))
    {
        var adet = await db.Satirlar.CountAsync();
        if (adet != SatirSayisi)
            throw new InvalidOperationException($"{kaynak}: tabloda {SatirSayisi} satır olmalıydı, {adet} var.");

        var sqlSirasi = await db.Satirlar.AsNoTracking().OrderBy(x => x.Id).Select(x => x.Sira).ToListAsync();
        var eklemeSirasiyla = sqlSirasi.SequenceEqual(Enumerable.Range(1, SatirSayisi));

        if ((kaynak is Kaynak.EfCore or Kaynak.Sunucu) && !eklemeSirasiyla)
            throw new InvalidOperationException($"{kaynak}: ORDER BY Id ekleme sırasını vermeliydi.");

        if ((kaynak is Kaynak.NewGuid or Kaynak.Version7 or Kaynak.Version7ArtanAn) && eklemeSirasiyla)
            throw new InvalidOperationException($"{kaynak}: ORDER BY Id ekleme sırasını vermemeliydi.");
    }

    if (kaynak == Kaynak.Version7ArtanAn && !uretilen.Zip(uretilen.Skip(1)).All(p => p.First.CompareTo(p.Second) < 0))
        throw new InvalidOperationException("Artan zaman damgalı v7 anahtarları .NET'in karşılaştırmasında sıralı olmalıydı.");

    await using (var db = new IstemciContext(istemciKurulumu))
        return await db.Database.SqlQueryRaw<int>(Tablo.YaprakSayfaSql).SingleAsync();
}

async Task KarsilastirmayiDogrulaAsync()
{
    var sondaBir = Guid.Parse("00000000-0000-0000-0000-000000000001");
    var bastaBir = Guid.Parse("01000000-0000-0000-0000-000000000000");

    if (sondaBir.CompareTo(bastaBir) >= 0)
        throw new InvalidOperationException(".NET'in Guid karşılaştırması baştaki bayta öncelik vermeliydi.");

    await using var db = new IstemciContext(istemciKurulumu);
    var sqlSondakiniBuyukBuldu = await db.Database
        .SqlQuery<int>($"SELECT CASE WHEN {sondaBir} > {bastaBir} THEN 1 ELSE 0 END AS Value")
        .SingleAsync();

    if (sqlSondakiniBuyukBuldu != 1)
        throw new InvalidOperationException("SQL Server'ın uniqueidentifier karşılaştırması sondaki bayta öncelik vermeliydi.");

    var v7 = Guid.CreateVersion7(baslangic).ToString("N");
    if (Convert.ToInt64(v7[..12], 16) != baslangic.ToUnixTimeMilliseconds() || v7[12] != '7')
        throw new InvalidOperationException("Version 7 Guid'in ilk 12 hex hanesi milisaniye cinsinden Unix zamanı olmalıydı.");
}

async Task KosAsync(string komut)
{
    await using var db = new IstemciContext(istemciKurulumu);
    await db.Database.ExecuteSqlRawAsync(komut);
}
