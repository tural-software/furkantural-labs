using System.Reflection;
using FurkanTural_Labs_Application.Diagnostics;
using FurkanTural_Labs_Persistence.Registration;
using Lab_54_UpdateLostField;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

const int Artis = 10;
const string YeniBaslik = "Yeni başlık";

var assembly = Assembly.GetExecutingAssembly();
await using var provider = await LabsHost.StartAsync(assembly);

var connectionString = LabsHost.BuildConfiguration(assembly)
    .GetConnectionString(PersistenceServiceRegistration.ConnectionName)!;

var secenek = new DbContextOptionsBuilder<YaziContext>().UseSqlServer(connectionString).Options;

await KosAsync(YaziContext.OlusturSql);

try
{
    var report = new LabReport(
        title: "Lab_54 — Update(): okuma ile kaydetme arasında yapılan 10 görüntülenme artışından kaçı satırda kaldı",
        claim: "Her senaryo bir yazıyı okuyor, başka bir context aynı satırın sayacını ExecuteUpdateAsync ile 10 kez artırıyor, " +
               "ardından ilk context yalnızca başlığı değiştirip kaydediyor. Ölçülen şey, kaydetmeden sonra satırda kalan artış sayısı. " +
               "Her senaryo başlığın da yazıldığını denetliyor; yazılmadıysa laboratuvar hata verir.",
        metric: "Kalan artış");

    await report.MeasureAsync(
        "1) İzlenen okuma, yalnızca başlık değişti",
        Expectation.Exactly(Artis),
        () => YaziAsync(1, izlenen: true, (db, y) =>
        {
            y.Baslik = YeniBaslik;
            return db.SaveChangesAsync();
        }),
        note: "Değişiklik izleyicisi yalnızca başlığın değiştiğini gördü; UPDATE sayaca dokunmadı.");

    await report.MeasureAsync(
        "2) İzlemesiz okuma + Update(), artışlar okumadan önce",
        Expectation.Exactly(Artis),
        () => YaziAsync(2, izlenen: false, (db, y) =>
        {
            y.Baslik = YeniBaslik;
            db.Update(y);
            return db.SaveChangesAsync();
        }, artisOkumadanOnce: true),
        note: "Okunan sayaç artışları zaten içeriyordu; bütün satır yeniden yazıldı ama aynı değerle.");

    await report.MeasureAsync(
        "3) İzlemesiz okuma + Update(), artışlar okuma ile kaydetme arasında",
        Expectation.Exactly(0),
        () => YaziAsync(3, izlenen: false, (db, y) =>
        {
            y.Baslik = YeniBaslik;
            db.Update(y);
            return db.SaveChangesAsync();
        }),
        note: "Update() bütün özellikleri değişmiş saydı; UPDATE okunan eski sayacı da satıra yazdı.");

    await report.MeasureAsync(
        "4) İzlemesiz okuma + Entry().State = Modified",
        Expectation.Exactly(0),
        () => YaziAsync(4, izlenen: false, (db, y) =>
        {
            y.Baslik = YeniBaslik;
            db.Entry(y).State = EntityState.Modified;
            return db.SaveChangesAsync();
        }),
        note: "Durumu elle Modified yapmak Update() ile aynı işaretlemeyi yapıyor.");

    await report.MeasureAsync(
        "5) İzlenen okuma + Update()",
        Expectation.Exactly(0),
        () => YaziAsync(5, izlenen: true, (db, y) =>
        {
            y.Baslik = YeniBaslik;
            db.Update(y);
            return db.SaveChangesAsync();
        }),
        note: "Nesne izleniyor olsa da Update() bütün özellikleri değişmiş işaretledi.");

    await report.MeasureAsync(
        "6) İzlemesiz okuma + Attach, yalnızca başlık IsModified",
        Expectation.Exactly(Artis),
        () => YaziAsync(6, izlenen: false, (db, y) =>
        {
            y.Baslik = YeniBaslik;
            db.Attach(y);
            db.Entry(y).Property(x => x.Baslik).IsModified = true;
            return db.SaveChangesAsync();
        }),
        note: "Attach satırı değişmemiş olarak izlemeye aldı; UPDATE yalnızca işaretlenen başlığı yazdı.");

    await report.MeasureAsync(
        "7) İzlemesiz okuma + Update(), sayaç IsModified = false",
        Expectation.Exactly(Artis),
        () => YaziAsync(7, izlenen: false, (db, y) =>
        {
            y.Baslik = YeniBaslik;
            db.Update(y);
            db.Entry(y).Property(x => x.Sayac).IsModified = false;
            return db.SaveChangesAsync();
        }),
        note: "Sayaç işaretten çıkarıldı; geri kalan bütün sütunlar yine yazıldı.");

    await report.MeasureAsync(
        "8) İzlemesiz okuma + Attach + CurrentValues.SetValues(form)",
        Expectation.Exactly(Artis),
        () => YaziAsync(8, izlenen: false, (db, y) =>
        {
            var form = Kopya(y);
            form.Baslik = YeniBaslik;
            db.Attach(y);
            db.Entry(y).CurrentValues.SetValues(form);
            return db.SaveChangesAsync();
        }),
        note: "Formdaki sayaç okunan değere eşitti; SetValues yalnızca farklı olan başlığı değişmiş işaretledi.");

    await report.MeasureAsync(
        "9) İzlemesiz okuma + ExecuteUpdateAsync, yalnızca başlık",
        Expectation.Exactly(Artis),
        () => YaziAsync(9, izlenen: false, (db, y)
            => db.Yazilar.Where(x => x.Id == y.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.Baslik, YeniBaslik))),
        note: "Komut yalnızca başlık sütununu yazdı.");

    await report.MeasureAsync(
        "10) rowversion sütunu + izlemesiz okuma + Update()",
        Expectation.Exactly(Artis),
        () => SurumluAsync(1),
        note: "Artışlar sürümü değiştirdi; UPDATE eşleşecek satır bulamadı ve DbUpdateConcurrencyException fırladı. Başlık yazılmadı.");

    return report.Print();
}
finally
{
    await KosAsync(YaziContext.KaldirSql);
}

async Task<int> YaziAsync(int id, bool izlenen, Func<YaziContext, Yazi, Task> kaydet, bool artisOkumadanOnce = false)
{
    if (artisOkumadanOnce)
        await ArtirAsync(id);

    await using (var db = new YaziContext(secenek))
    {
        var sorgu = izlenen ? db.Yazilar : db.Yazilar.AsNoTracking();
        var yazi = await sorgu.SingleAsync(x => x.Id == id);

        if (!artisOkumadanOnce)
            await ArtirAsync(id);

        await kaydet(db, yazi);
    }

    await using var okuyucu = new YaziContext(secenek);
    var satir = await okuyucu.Yazilar.AsNoTracking().SingleAsync(x => x.Id == id);

    if (satir.Baslik != YeniBaslik)
        throw new InvalidOperationException($"Başlık yazılmadı: '{satir.Baslik}'.");

    return satir.Sayac - YaziContext.Baslangic;
}

async Task<int> SurumluAsync(int id)
{
    var cakisma = false;

    await using (var db = new YaziContext(secenek))
    {
        var yazi = await db.SurumluYazilar.AsNoTracking().SingleAsync(x => x.Id == id);

        await using (var diger = new YaziContext(secenek))
        {
            for (var i = 0; i < Artis; i++)
                await diger.SurumluYazilar.Where(x => x.Id == id)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.Sayac, x => x.Sayac + 1));
        }

        yazi.Baslik = YeniBaslik;
        db.Update(yazi);

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            cakisma = true;
        }
    }

    if (!cakisma)
        throw new InvalidOperationException("DbUpdateConcurrencyException bekleniyordu.");

    await using var okuyucu = new YaziContext(secenek);
    var satir = await okuyucu.SurumluYazilar.AsNoTracking().SingleAsync(x => x.Id == id);

    if (satir.Baslik != YaziContext.EskiBaslik)
        throw new InvalidOperationException($"Başlık değişmemeliydi: '{satir.Baslik}'.");

    return satir.Sayac - YaziContext.Baslangic;
}

async Task ArtirAsync(int id)
{
    await using var db = new YaziContext(secenek);
    for (var i = 0; i < Artis; i++)
        await db.Yazilar.Where(x => x.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Sayac, x => x.Sayac + 1));
}

async Task KosAsync(string komut)
{
    await using var db = new YaziContext(secenek);
    await db.Database.ExecuteSqlRawAsync(komut);
}

static Yazi Kopya(Yazi y) => new()
{
    Id = y.Id,
    Baslik = y.Baslik,
    Icerik = y.Icerik,
    Slug = y.Slug,
    Sayac = y.Sayac,
    CreatedAt = y.CreatedAt,
    CreatedBy = y.CreatedBy,
    UpdatedAt = y.UpdatedAt,
    UpdatedBy = y.UpdatedBy,
    IsActive = y.IsActive,
    IsDeleted = y.IsDeleted,
    DeletedAt = y.DeletedAt,
    DeletedBy = y.DeletedBy
};
