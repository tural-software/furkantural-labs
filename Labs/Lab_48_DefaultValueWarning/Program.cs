using FurkanTural_Labs_Application.Diagnostics;
using Lab_48_DefaultValueWarning;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Logging;

List<EventData> olaylar = [];

var secenekler = new DbContextOptionsBuilder<YaziContext>()
    .UseSqlServer()
    .ReplaceService<IModelCacheKeyFactory, YapilandirmaAnahtari>()
    .LogTo((_, seviye) => seviye >= LogLevel.Warning, olaylar.Add)
    .Options;

var report = new LabReport(
    title: "Lab_48 — Veritabanı varsayılanı: model kurulurken kaç uyarı",
    claim: "Lab_48_DefaultValueSentinel'deki yapılandırmalar burada yalnızca modele dönüştürülüyor; veritabanına " +
           "bağlanılmıyor. Ölçülen şey, EF Core'un model doğrulamasında Warning seviyesinde yazdığı " +
           "BoolWithDefaultWarning olayı.",
    metric: "Uyarı");

await report.MeasureAsync(
    "1) Modelde varsayılan yok",
    Expectation.Exactly(0),
    () => UyarilariSay(Yapilandirma.VarsayilanYok),
    note: "Varsayılan yok, uyarılacak bir şey yok.");

await report.MeasureAsync(
    "2) Durum: HasDefaultValue(Yayinda)",
    Expectation.Exactly(1),
    () => UyarilariSay(Yapilandirma.DurumVarsayilani, nameof(Yazi.Durum)),
    note: "Uyarı Durum'u gösteriyor.");

await report.MeasureAsync(
    "3) YorumSiniri: HasDefaultValue(50)",
    Expectation.Exactly(0),
    () => UyarilariSay(Yapilandirma.YorumSiniriVarsayilani),
    note: "Sentinel laboratuvarında 100 satırın 100'ü yanlış yazılan yapılandırma; burada uyarı yok.");

await report.MeasureAsync(
    "4) OkunmaSayisi: HasDefaultValue(0)",
    Expectation.Exactly(0),
    () => UyarilariSay(Yapilandirma.OkunmaSayisiVarsayilani),
    note: "Varsayılan CLR varsayılanıyla aynı; uyarı yok.");

await report.MeasureAsync(
    "5) YorumaAcik: HasDefaultValue(true)",
    Expectation.Exactly(0),
    () => UyarilariSay(Yapilandirma.YorumaAcikVarsayilani),
    note: "Sentinel true; false gönderiliyor, uyarılacak bir şey yok.");

await report.MeasureAsync(
    "6) YorumaAcik: HasDefaultValueSql(\"CONVERT(bit, 1)\")",
    Expectation.Exactly(1),
    () => UyarilariSay(Yapilandirma.YorumaAcikSqlVarsayilani, nameof(Yazi.YorumaAcik)),
    note: "Uyarı YorumaAcik'i gösteriyor.");

await report.MeasureAsync(
    "7) Durum: HasDefaultValue(Yayinda) + HasSentinel(Yayinda)",
    Expectation.Exactly(0),
    () => UyarilariSay(Yapilandirma.DurumSentinel),
    note: "Sentinel elle ayarlanınca uyarı kalkıyor.");

await report.MeasureAsync(
    "8) Durum: HasDefaultValue(Yayinda), nullable backing field",
    Expectation.Exactly(0),
    () => UyarilariSay(Yapilandirma.DurumNullableAlan),
    note: "Nullable alanla da uyarı yok.");

await report.MeasureAsync(
    "9) 2, 3 ve 6 aynı modelde",
    Expectation.Exactly(2),
    () => UyarilariSay(Yapilandirma.UcVarsayilan, nameof(Yazi.Durum), nameof(Yazi.YorumaAcik)),
    note: "Sentinel laboratuvarında üçü de ayrı ayrı 100 satırın 100'ünü yanlış yazdı; burada uyarı Durum ve " +
          "YorumaAcik için geliyor, YorumSiniri için gelmiyor.");

HataSinamasi();

return report.Print();

Task<int> UyarilariSay(Yapilandirma yapilandirma, params string[] uyarilanlar)
{
    olaylar.Clear();
    using (var db = new YaziContext(secenekler, yapilandirma))
        _ = db.Model;

    if (olaylar.Any(o => o.EventId.Id != RelationalEventId.BoolWithDefaultWarning.Id))
        throw new InvalidOperationException(
            "Beklenmeyen uyarı: " + string.Join(" | ", olaylar.Select(o => o.EventId.Name)));

    var gosterilen = olaylar
        .Select(o => ((PropertyEventData)o).Property.Name)
        .Order(StringComparer.Ordinal)
        .ToArray();
    var beklenen = uyarilanlar.Order(StringComparer.Ordinal).ToArray();
    if (!gosterilen.SequenceEqual(beklenen))
        throw new InvalidOperationException(
            $"Uyarılar [{string.Join(", ", beklenen)}] özelliklerini göstermeliydi, [{string.Join(", ", gosterilen)}] gösterdi.");

    return Task.FromResult(olaylar.Count);
}

void HataSinamasi()
{
    var hataya = new DbContextOptionsBuilder<YaziContext>()
        .UseSqlServer()
        .ReplaceService<IModelCacheKeyFactory, YapilandirmaAnahtari>()
        .ConfigureWarnings(w => w.Throw(RelationalEventId.BoolWithDefaultWarning))
        .Options;

    try
    {
        using var db = new YaziContext(hataya, Yapilandirma.DurumVarsayilani);
        _ = db.Model;
        throw new InvalidOperationException("Uyarı hataya çevrilince Durum modeli kurulmamalıydı.");
    }
    catch (InvalidOperationException ex) when (ex.Message.Contains(nameof(RelationalEventId.BoolWithDefaultWarning), StringComparison.Ordinal))
    {
    }

    using (var db = new YaziContext(hataya, Yapilandirma.YorumSiniriVarsayilani))
        _ = db.Model;
}
