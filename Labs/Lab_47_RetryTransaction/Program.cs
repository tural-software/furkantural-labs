using System.Reflection;
using FurkanTural_Labs_Application.Diagnostics;
using FurkanTural_Labs_Persistence.Registration;
using Lab_47_RetryTransaction;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

var assembly = Assembly.GetExecutingAssembly();
await using var provider = await LabsHost.StartAsync(assembly);

var connectionString = LabsHost.BuildConfiguration(assembly)
    .GetConnectionString(PersistenceServiceRegistration.ConnectionName)!;

var plan = new ArizaPlani();
var dayanikli = new DbContextOptionsBuilder<SiparisContext>()
    .UseSqlServer(connectionString, sql =>
        sql.EnableRetryOnFailure(maxRetryCount: 3, maxRetryDelay: TimeSpan.FromMilliseconds(50), errorNumbersToAdd: null))
    .AddInterceptors(new KomutArizasi(plan), new CommitArizasi(plan))
    .Options;
var sayim = new DbContextOptionsBuilder<SiparisContext>().UseSqlServer(connectionString).Options;

const string IcindeAd = "Sipariş blok içinde oluşturuluyor";
const string DisindaAd = "Sipariş blok dışında, SaveChanges()";
const string ErteliAd = "SaveChanges(acceptAllChangesOnSuccess: false)";
const string DogrulamaliAd = "ExecuteInTransactionAsync + verifySucceeded";

Senaryo[] senaryolar =
[
    new(IcindeAd, BlokIcindeAsync, Ariza.IstekUlasmadan, Siparis: 2, Deneme: 2, Dogrulama: 0, Izlenen: 2, Commit: 1,
        "İlk denemenin siparişi izleyicide Added kaldı; ikinci deneme yeni bir sipariş daha ekledi ve ikisi birlikte " +
        "yazıldı."),
    new(IcindeAd, BlokIcindeAsync, Ariza.CommitOncesi, Siparis: 1, Deneme: 2, Dogrulama: 0, Izlenen: 2, Commit: 1,
        "İlk sipariş yazıldı, kabul edildi ve geri alındı; izleyicide Unchanged bir hayalet kaldı. İkinci deneme " +
        "yeni siparişi yazdı."),
    new(IcindeAd, BlokIcindeAsync, Ariza.CommitSonrasi, Siparis: 2, Deneme: 2, Dogrulama: 0, Izlenen: 2, Commit: 2,
        "İlk commit tamamlanmıştı; ikinci deneme yeni bir sipariş daha yazıp commit etti."),
    new(DisindaAd, BlokDisindaAsync, Ariza.IstekUlasmadan, Siparis: 1, Deneme: 2, Dogrulama: 0, Izlenen: 1, Commit: 1,
        "Başarısız SaveChanges siparişi Added bıraktı; ikinci deneme aynı siparişi yazdı."),
    new(DisindaAd, BlokDisindaAsync, Ariza.CommitOncesi, Siparis: 0, Deneme: 2, Dogrulama: 0, Izlenen: 1, Commit: 1,
        "SaveChanges başarılı olduğu için sipariş Unchanged sayıldı, sonra transaction geri alındı. İkinci deneme " +
        "yazacak bir şey bulmadı ve boş bir transaction'ı commit etti. Kod başarı döndü, sipariş yok."),
    new(DisindaAd, BlokDisindaAsync, Ariza.CommitSonrasi, Siparis: 1, Deneme: 2, Dogrulama: 0, Izlenen: 1, Commit: 2,
        "İkinci deneme yazacak bir şey bulmadı; ilk commit zaten kalıcıydı."),
    new(ErteliAd, KabulErteliAsync, Ariza.IstekUlasmadan, Siparis: 1, Deneme: 2, Dogrulama: 0, Izlenen: 1, Commit: 1,
        "Sipariş Added kaldı ve ikinci denemede yazıldı."),
    new(ErteliAd, KabulErteliAsync, Ariza.CommitOncesi, Siparis: 1, Deneme: 2, Dogrulama: 0, Izlenen: 1, Commit: 1,
        "Kabul ertelendiği için sipariş geri alındıktan sonra da Added'dı; ikinci deneme onu yeniden yazdı."),
    new(ErteliAd, KabulErteliAsync, Ariza.CommitSonrasi, Siparis: 2, Deneme: 2, Dogrulama: 0, Izlenen: 1, Commit: 2,
        "İlk commit kalıcıydı ama sipariş hâlâ Added'dı; ikinci deneme onu bir kez daha yazdı."),
    new(DogrulamaliAd, DogrulamaliAsync, Ariza.IstekUlasmadan, Siparis: 1, Deneme: 2, Dogrulama: 0, Izlenen: 1, Commit: 1,
        "Arıza commit'ten önce olduğu için doğrulama çağrılmadı; strateji doğrudan yeniden denedi."),
    new(DogrulamaliAd, DogrulamaliAsync, Ariza.CommitOncesi, Siparis: 1, Deneme: 2, Dogrulama: 1, Izlenen: 1, Commit: 1,
        "Doğrulama siparişi bulamadı; strateji yeniden denedi ve sipariş yazıldı."),
    new(DogrulamaliAd, DogrulamaliAsync, Ariza.CommitSonrasi, Siparis: 1, Deneme: 1, Dogrulama: 1, Izlenen: 1, Commit: 1,
        "Doğrulama siparişi buldu; strateji işlemi başarılı saydı ve yeniden denemedi.")
];

await KosAsync(SiparisContext.OlusturSql);

try
{
    var report = new LabReport(
        title: "Lab_47 — Yeniden denenen transaction: tek sipariş isteği kaç sipariş yazıyor",
        claim: "Her senaryoda sipariş, CreateExecutionStrategy() içinde açılan bir transaction'la yazılıyor ve bağlantı " +
               "bir kez kopuyor: INSERT sunucuya ulaşmadan, commit'ten önce ya da commit tamamlandıktan sonra yanıt " +
               "dönerken. Strateji her seferinde bloğu yeniden çalıştırıyor ve çağıran istisna görmüyor. Ölçülen şey, " +
               "isteğin anahtarıyla tabloya yazılmış sipariş satırı.",
        metric: "Sipariş");

    var sira = 0;
    foreach (var s in senaryolar)
        await report.MeasureAsync(
            $"{++sira,2}) {s.Ad} — {ArizaAdi(s.Ariza)}",
            Expectation.Exactly(s.Siparis),
            () => SiparisVerAsync(s),
            note: s.Not);

    return report.Print();
}
finally
{
    await KosAsync(SiparisContext.KaldirSql);
}

async Task<int> SiparisVerAsync(Senaryo s)
{
    var anahtar = Guid.NewGuid();
    var sayac = new Sayac();
    plan.Kur(s.Ariza);

    await using (var db = new SiparisContext(dayanikli))
    {
        await s.Islem(db, anahtar, sayac);
        var izlenen = db.ChangeTracker.Entries<Siparis>().ToList();
        if (izlenen.Any(e => e.State != EntityState.Unchanged))
            throw new InvalidOperationException("İşlem bittiğinde izleyicide kaydedilmemiş değişiklik kalmamalıydı.");
        if (izlenen.Count != s.Izlenen)
            throw new InvalidOperationException($"İzleyicide {s.Izlenen} sipariş olmalıydı, {izlenen.Count} var.");
    }

    if (!plan.Tetiklendi)
        throw new InvalidOperationException("Arıza tetiklenmedi.");
    if (sayac.Deneme != s.Deneme)
        throw new InvalidOperationException($"Blok {s.Deneme} kez çalışmalıydı, {sayac.Deneme} kez çalıştı.");
    if (sayac.Dogrulama != s.Dogrulama)
        throw new InvalidOperationException($"Doğrulama {s.Dogrulama} kez çağrılmalıydı, {sayac.Dogrulama} kez çağrıldı.");
    if (plan.TamamlananCommit != s.Commit)
        throw new InvalidOperationException($"{s.Commit} commit tamamlanmalıydı, {plan.TamamlananCommit} tamamlandı.");

    await using var say = new SiparisContext(sayim);
    return await say.Siparisler.CountAsync(x => x.IstekAnahtari == anahtar);
}

static string ArizaAdi(Ariza ariza) => ariza switch
{
    Ariza.IstekUlasmadan => "INSERT ulaşmadan koptu",
    Ariza.CommitOncesi => "commit'ten önce koptu",
    _ => "commit oldu, yanıt kayboldu"
};

static Siparis YeniSiparis(Guid anahtar) => new() { IstekAnahtari = anahtar, Tutar = 250m };

static async Task BlokIcindeAsync(SiparisContext db, Guid anahtar, Sayac sayac)
{
    var strateji = db.Database.CreateExecutionStrategy();
    await strateji.ExecuteAsync(async () =>
    {
        sayac.Deneme++;
        await using var transaction = await db.Database.BeginTransactionAsync();
        db.Siparisler.Add(YeniSiparis(anahtar));
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    });
}

static async Task BlokDisindaAsync(SiparisContext db, Guid anahtar, Sayac sayac)
{
    db.Siparisler.Add(YeniSiparis(anahtar));
    var strateji = db.Database.CreateExecutionStrategy();
    await strateji.ExecuteAsync(async () =>
    {
        sayac.Deneme++;
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    });
}

static async Task KabulErteliAsync(SiparisContext db, Guid anahtar, Sayac sayac)
{
    db.Siparisler.Add(YeniSiparis(anahtar));
    var strateji = db.Database.CreateExecutionStrategy();
    await strateji.ExecuteAsync(async () =>
    {
        sayac.Deneme++;
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.SaveChangesAsync(acceptAllChangesOnSuccess: false);
        await transaction.CommitAsync();
    });
    db.ChangeTracker.AcceptAllChanges();
}

static async Task DogrulamaliAsync(SiparisContext db, Guid anahtar, Sayac sayac)
{
    db.Siparisler.Add(YeniSiparis(anahtar));
    var strateji = db.Database.CreateExecutionStrategy();
    await strateji.ExecuteInTransactionAsync(
        db,
        operation: (context, ct) =>
        {
            sayac.Deneme++;
            return context.SaveChangesAsync(acceptAllChangesOnSuccess: false, ct);
        },
        verifySucceeded: (context, ct) =>
        {
            sayac.Dogrulama++;
            return context.Siparisler.AsNoTracking().AnyAsync(x => x.IstekAnahtari == anahtar, ct);
        });
    db.ChangeTracker.AcceptAllChanges();
}

async Task KosAsync(string komut)
{
    await using var db = new SiparisContext(sayim);
    await db.Database.ExecuteSqlRawAsync(komut);
}

sealed class Sayac
{
    public int Deneme { get; set; }
    public int Dogrulama { get; set; }
}

sealed record Senaryo(
    string Ad,
    Func<SiparisContext, Guid, Sayac, Task> Islem,
    Ariza Ariza,
    int Siparis,
    int Deneme,
    int Dogrulama,
    int Izlenen,
    int Commit,
    string Not);
