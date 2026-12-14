using System.Reflection;
using FurkanTural_Labs_Application.Diagnostics;
using FurkanTural_Labs_Persistence.Registration;
using Lab_54_UpdateColumns;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

const int TumSutunlar = 12;
const string YeniBaslik = "Yeni başlık";

var assembly = Assembly.GetExecutingAssembly();
await using var provider = await LabsHost.StartAsync(assembly);

var connectionString = LabsHost.BuildConfiguration(assembly)
    .GetConnectionString(PersistenceServiceRegistration.ConnectionName)!;

var duz = new DbContextOptionsBuilder<YaziContext>()
    .UseSqlServer(connectionString)
    .AddInterceptors(new UpdateYakalayici())
    .Options;

var damgali = new DbContextOptionsBuilder<YaziContext>()
    .UseSqlServer(connectionString)
    .AddInterceptors(new UpdateYakalayici(), new DamgaInterceptor())
    .Options;

await KosAsync(YaziContext.OlusturSql);

try
{
    var report = new LabReport(
        title: "Lab_54 — Update(): yalnızca başlık değişince UPDATE kaç sütun yazdı",
        claim: "Tablonun anahtar dışında 12 sütunu var. Her senaryo bir satırı okuyor, yalnızca başlığı değiştiriyor ve kaydediyor. " +
               "Ölçülen şey, EF Core'un gönderdiği UPDATE komutunun SET bölümündeki sütun sayısı; komut bir interceptor ile yakalanıyor. " +
               "Komut gitmediyse sayı 0. Her senaryo başlığın satıra yazıldığını da denetliyor.",
        metric: "Sütun");

    await report.MeasureAsync(
        "1) İzlenen okuma, başlık değişti",
        Expectation.Exactly(1),
        () => SutunAsync(1, izlenen: true, damga: false, YeniBaslik, (db, y) =>
        {
            y.Baslik = YeniBaslik;
            return db.SaveChangesAsync();
        }),
        note: "DetectChanges okunan değerlerle karşılaştırdı ve yalnızca başlığı farklı buldu.");

    await report.MeasureAsync(
        "2) İzlenen okuma, başlığa aynı değer atandı",
        Expectation.Exactly(0),
        () => SutunAsync(2, izlenen: true, damga: false, YaziContext.EskiBaslik, (db, y) =>
        {
            y.Baslik = YaziContext.EskiBaslik;
            return db.SaveChangesAsync();
        }),
        note: "Değer değişmedi; veritabanına UPDATE gitmedi.");

    await report.MeasureAsync(
        "3) İzlemesiz okuma + Update()",
        Expectation.Exactly(TumSutunlar),
        () => SutunAsync(3, izlenen: false, damga: false, YeniBaslik, (db, y) =>
        {
            y.Baslik = YeniBaslik;
            db.Update(y);
            return db.SaveChangesAsync();
        }),
        note: "Okunan değerler elde yok; Update() anahtar dışındaki her özelliği değişmiş işaretledi.");

    await report.MeasureAsync(
        "4) İzlenen okuma + Update()",
        Expectation.Exactly(TumSutunlar),
        () => SutunAsync(4, izlenen: true, damga: false, YeniBaslik, (db, y) =>
        {
            y.Baslik = YeniBaslik;
            db.Update(y);
            return db.SaveChangesAsync();
        }),
        note: "Okunan değerler izleyicide duruyordu; Update() onlara bakmadan hepsini işaretledi.");

    await report.MeasureAsync(
        "5) İzlemesiz okuma + Entry().State = Modified",
        Expectation.Exactly(TumSutunlar),
        () => SutunAsync(5, izlenen: false, damga: false, YeniBaslik, (db, y) =>
        {
            y.Baslik = YeniBaslik;
            db.Entry(y).State = EntityState.Modified;
            return db.SaveChangesAsync();
        }),
        note: "Durumu elle Modified yapmak Update() ile aynı sonucu verdi.");

    await report.MeasureAsync(
        "6) İzlemesiz okuma + Attach, yalnızca başlık IsModified",
        Expectation.Exactly(1),
        () => SutunAsync(6, izlenen: false, damga: false, YeniBaslik, (db, y) =>
        {
            y.Baslik = YeniBaslik;
            db.Attach(y);
            db.Entry(y).Property(x => x.Baslik).IsModified = true;
            return db.SaveChangesAsync();
        }),
        note: "Yalnızca işaretlenen sütun yazıldı.");

    await report.MeasureAsync(
        "7) İzlemesiz okuma + Update(), sayaç IsModified = false",
        Expectation.Exactly(TumSutunlar - 1),
        () => SutunAsync(7, izlenen: false, damga: false, YeniBaslik, (db, y) =>
        {
            y.Baslik = YeniBaslik;
            db.Update(y);
            db.Entry(y).Property(x => x.Sayac).IsModified = false;
            return db.SaveChangesAsync();
        }),
        note: "İşaretten yalnızca sayaç çıktı; kalan 11 sütun yine yazıldı.");

    await report.MeasureAsync(
        "8) İzlemesiz okuma + Attach + CurrentValues.SetValues(form)",
        Expectation.Exactly(1),
        () => SutunAsync(8, izlenen: false, damga: false, YeniBaslik, (db, y) =>
        {
            var form = Kopya(y);
            form.Baslik = YeniBaslik;
            db.Attach(y);
            db.Entry(y).CurrentValues.SetValues(form);
            return db.SaveChangesAsync();
        }),
        note: "SetValues her değeri mevcut değerle karşılaştırdı; yalnızca başlık farklıydı.");

    await report.MeasureAsync(
        "9) İzlenen okuma, başlık değişti, damga interceptor'ı",
        Expectation.Exactly(2),
        () => SutunAsync(9, izlenen: true, damga: true, YeniBaslik, (db, y) =>
        {
            y.Baslik = YeniBaslik;
            return db.SaveChangesAsync();
        }),
        note: "Interceptor değişen satıra UpdatedAt yazdı; başlıkla birlikte iki sütun.");

    await report.MeasureAsync(
        "10) İzlemesiz okuma + Update(), damga interceptor'ı",
        Expectation.Exactly(TumSutunlar),
        () => SutunAsync(10, izlenen: false, damga: true, YeniBaslik, (db, y) =>
        {
            y.Baslik = YeniBaslik;
            db.Update(y);
            return db.SaveChangesAsync();
        }),
        note: "UpdatedAt zaten 12 sütunun içindeydi; sayı değişmedi.");

    await report.MeasureAsync(
        "11) İzlemesiz okuma + Attach, başlık IsModified, damga interceptor'ı",
        Expectation.Exactly(2),
        () => SutunAsync(11, izlenen: false, damga: true, YeniBaslik, (db, y) =>
        {
            y.Baslik = YeniBaslik;
            db.Attach(y);
            db.Entry(y).Property(x => x.Baslik).IsModified = true;
            return db.SaveChangesAsync();
        }),
        note: "İşaretlenen başlık ve interceptor'ın yazdığı UpdatedAt.");

    return report.Print();
}
finally
{
    await KosAsync(YaziContext.KaldirSql);
}

async Task<int> SutunAsync(int id, bool izlenen, bool damga, string beklenenBaslik, Func<YaziContext, Yazi, Task> kaydet)
{
    int sutun;

    await using (var db = new YaziContext(damga ? damgali : duz))
    {
        var sorgu = izlenen ? db.Yazilar : db.Yazilar.AsNoTracking();
        var yazi = await sorgu.SingleAsync(x => x.Id == id);

        UpdateYakalayici.Sifirla();
        await kaydet(db, yazi);

        var komutlar = UpdateYakalayici.Komutlar;
        if (komutlar.Count > 1)
            throw new InvalidOperationException($"Tek UPDATE bekleniyordu, {komutlar.Count} geldi.");

        sutun = komutlar.Count == 0 ? 0 : UpdateYakalayici.SetSutunlari(komutlar[0]);
    }

    await using var okuyucu = new YaziContext(duz);
    var satir = await okuyucu.Yazilar.AsNoTracking().SingleAsync(x => x.Id == id);

    if (satir.Baslik != beklenenBaslik)
        throw new InvalidOperationException($"Başlık '{beklenenBaslik}' olmalıydı: '{satir.Baslik}'.");

    return sutun;
}

async Task KosAsync(string komut)
{
    await using var db = new YaziContext(duz);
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
