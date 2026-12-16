using System.Reflection;
using FurkanTural_Labs_Application.Diagnostics;
using FurkanTural_Labs_Persistence.Registration;
using FurkanTural_Labs_Persistence.Seed;
using Lab_61_RawSqlInjection;
using Microsoft.EntityFrameworkCore;

await using var provider = await LabsHost.StartAsync(Assembly.GetExecutingAssembly());
var duzenek = new Duzenek(provider);

const int Tum = LabsSeeder.BlogCount;

var report = new LabReport(
    title: "Lab_61 — Ham SQL: değer SQL metnine yapıştırılınca ya da parametreye gidince sorgu kaç satır döndürüyor, kaç satır değiştiriyor",
    claim: $"Blogs tablosunda {Tum:N0} yazı var, başlıkları benzersiz. Her senaryo geri alınan bir işlemin içinde çalışıyor; işlem " +
           $"önce {Girdiler.KesmeliYaziId} numaralı yazının başlığını \"{Girdiler.KesmeliBaslik}\" yapıyor. Aynı başlık araması ve aynı " +
           "güncelleme FromSqlRaw, FromSql, ExecuteSqlRaw, ExecuteSql ve Dapper ile yazılıyor; değer ya SQL metnine yapıştırılıyor ya da " +
           $"parametre olarak gidiyor. Girdiler: sıradan bir başlık, kesme işaretli başlık, \"{Girdiler.HepsiniGetir}\" ve " +
           $"\"{Girdiler.PespeseKomut}\". Son senaryoda işlem ayrıca {Girdiler.ParametreAdliYaziId} numaralı yazının başlığını " +
           $"\"{Girdiler.ParametreAdi}\" yapıyor. Ölçülen şey sorgunun döndürdüğü ya da değiştirdiği Blogs satırı; doğru bir başlık " +
           "araması başlığı tutan tek satırı döndürür, saldırı girdisinde hiçbir satır döndürmez ve hiçbir satırı değiştirmez.",
    metric: "Satır");

await report.MeasureAsync(
    "1) FromSqlRaw, interpolasyon — sıradan başlık",
    Expectation.Exactly(1),
    () => duzenek.SatirAsync(db => Sorgular.RawInterpolasyonAsync(db, Girdiler.SiradanBaslik)),
    note: "Mutlu yol: değer metne yapıştırıldı ve sorgu doğru satırı buldu.");

await report.MeasureAsync(
    "2) FromSqlRaw, interpolasyon — kesme işaretli başlık",
    Expectation.Exactly(0),
    () => duzenek.HataylaAsync("2) FromSqlRaw, interpolasyon — kesme işaretli başlık",
        db => Sorgular.RawInterpolasyonAsync(db, Girdiler.KesmeliBaslik), 102, 105),
    note: "Başlıktaki kesme işareti metni erken kapattı; SQL Server sorguyu derlemedi, var olan yazı bulunamadı.");

await report.MeasureAsync(
    "3) FromSqlRaw, interpolasyon — x' OR '1'='1",
    Expectation.Exactly(Tum),
    () => duzenek.SatirAsync(db => Sorgular.RawInterpolasyonAsync(db, Girdiler.HepsiniGetir)),
    note: "Girdi WHERE koşulunun parçası oldu; koşul her satır için doğru.");

await report.MeasureAsync(
    "4) FromSqlRaw, önceden kurulan metin — x' OR '1'='1",
    Expectation.Exactly(Tum),
    () => duzenek.SatirAsync(db => Sorgular.RawHazirMetinAsync(db, Girdiler.HepsiniGetir)),
    note: "3 ile aynı SQL; tek fark interpolasyonun önce bir değişkene yazılması.");

await report.MeasureAsync(
    "5) FromSqlRaw, interpolasyon — peş peşe komut, değişen satır",
    Expectation.Exactly(Tum),
    () => duzenek.IsaretlenenAsync("5) FromSqlRaw, interpolasyon — peş peşe komut, değişen satır",
        db => Sorgular.RawInterpolasyonAsync(db, Girdiler.PespeseKomut), beklenenOkuma: 0),
    note: "Okuma sorgusu hiçbir satır döndürmedi (her çalıştırmada denetleniyor); arkasına eklenen UPDATE her satırı değiştirdi.");

await report.MeasureAsync(
    "6) FromSql — kesme işaretli başlık",
    Expectation.Exactly(1),
    () => duzenek.SatirAsync(db => Sorgular.FromSqlAsync(db, Girdiler.KesmeliBaslik)),
    note: "Değer @p0 parametresine gitti; kesme işareti metnin değil değerin parçası.");

await report.MeasureAsync(
    "7) FromSql — x' OR '1'='1",
    Expectation.Exactly(0),
    () => duzenek.SatirAsync(db => Sorgular.FromSqlAsync(db, Girdiler.HepsiniGetir)),
    note: "Bu metinde başlığı olan yazı yok.");

await report.MeasureAsync(
    "8) FromSql — peş peşe komut, değişen satır",
    Expectation.Exactly(0),
    () => duzenek.IsaretlenenAsync("8) FromSql — peş peşe komut, değişen satır",
        db => Sorgular.FromSqlAsync(db, Girdiler.PespeseKomut), beklenenOkuma: 0),
    note: "Okuma hiçbir satır döndürmedi; UPDATE yalnızca bir başlık değeriydi, çalışmadı.");

await report.MeasureAsync(
    "9) FromSqlRaw, {0} yer tutucusu — kesme işaretli başlık",
    Expectation.Exactly(1),
    () => duzenek.SatirAsync(db => Sorgular.RawYerTutucuAsync(db, Girdiler.KesmeliBaslik)),
    note: "Ayrı verilen argüman parametreye dönüştü; FromSqlRaw'ın kendisi enjeksiyon değil.");

await report.MeasureAsync(
    "10) FromSqlRaw, tırnak içinde N'{0}' — sıradan başlık",
    Expectation.Exactly(0),
    () => duzenek.SatirAsync(db => Sorgular.RawTirnakliYerTutucuAsync(db, Girdiler.SiradanBaslik)),
    note: "Yer tutucu tırnağın içinde kaldı: koşul, başlığı '@p0' olan yazıyı aradı.");

await report.MeasureAsync(
    "11) Dapper, interpolasyon — x' OR '1'='1",
    Expectation.Exactly(Tum),
    () => duzenek.SatirAsync(db => Sorgular.DapperInterpolasyonAsync(db, Girdiler.HepsiniGetir)),
    note: "Dapper metni olduğu gibi gönderdi; 3 ile aynı sonuç.");

await report.MeasureAsync(
    "12) Dapper, @Baslik parametresi — x' OR '1'='1",
    Expectation.Exactly(0),
    () => duzenek.SatirAsync(db => Sorgular.DapperParametreAsync(db, Girdiler.HepsiniGetir)),
    note: "Değer anonim nesneden parametreye gitti.");

await report.MeasureAsync(
    "13) ExecuteSqlRaw, interpolasyon — x' OR '1'='1, etkilenen satır",
    Expectation.Exactly(Tum),
    () => duzenek.SatirAsync(db => Sorgular.ExecuteRawInterpolasyonAsync(db, Girdiler.HepsiniGetir)),
    note: "Tek yazının görüntülenmesini artırması gereken UPDATE bütün tabloyu güncelledi.");

await report.MeasureAsync(
    "14) ExecuteSql — x' OR '1'='1, etkilenen satır",
    Expectation.Exactly(0),
    () => duzenek.SatirAsync(db => Sorgular.ExecuteSqlAsync(db, Girdiler.HepsiniGetir)),
    note: "Değer parametreye gitti; başlığı tutan satır yok.");

await report.MeasureAsync(
    "15) FromSql, ORDER BY {kolon} — sütun adı parametrede",
    Expectation.Exactly(0),
    () => duzenek.HataylaAsync("15) FromSql, ORDER BY {kolon} — sütun adı parametrede",
        db => Sorgular.SiralaFromSqlAsync(db, Girdiler.SiralamaKolonu), 1008),
    note: "Parametre bir değer taşır, sütun adı taşımaz; SQL Server sorguyu reddetti.");

await report.MeasureAsync(
    "16) FromSqlRaw, kapalı kümeden sütun adı — ilk 10 yazı",
    Expectation.Exactly(10),
    () => duzenek.SatirAsync(db => Sorgular.SiralaBeyazListeAsync(db, Girdiler.SiralamaKolonu)),
    note: "Metne giren sütun adı girdiden değil koddaki listeden seçildi.");

await report.MeasureAsync(
    "17) FromSqlRaw, tırnak içinde N'{0}' — başlığı @p0 olan yazı varken",
    Expectation.Exactly(1),
    () => duzenek.SatirAsync(
        db => Sorgular.RawTirnakliYerTutucuAsync(db, Girdiler.OlmayanBaslik),
        hazirlik: db => db.Blogs
            .Where(b => b.Id == Girdiler.ParametreAdliYaziId)
            .ExecuteUpdateAsync(s => s.SetProperty(b => b.Title, Girdiler.ParametreAdi))),
    note: "Argüman hiçbir yazının başlığı değildi; sorgu başlığı '@p0' olan yazıyı buldu. Yer tutucu bir parametre adına dönüştü, tırnak onu metin yaptı.");

var kod = report.Print();
duzenek.HatalariYaz();
return kod;
