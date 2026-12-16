# Lab_61 — Ham SQL: Değer Metne Yapıştırılınca ya da Parametreye Gidince Sorgu Kaç Satır Döndürüyor, Kaç Satır Değiştiriyor

İlgili yazı: [#61 — Ham SQL](https://blog.furkantural.com/Home/Post/61)

## İddia

EF Core'da ham SQL yazmanın iki yolu var ve ikisi de aynı görünen interpolasyonlu metni kabul ediyor.
`FromSql`, `ExecuteSql` ve `SqlQuery` metni `FormattableString` olarak alıyor; her `{değer}` bir DbParameter'a
dönüşüyor ve metinde `@p0` kalıyor. `FromSqlRaw`, `ExecuteSqlRaw` ve `SqlQueryRaw` ise `string` alıyor;
interpolasyon çağrıdan önce çözülüyor ve değer SQL metninin kendisine yapıştırılıyor. Dapper'ın `QueryAsync`'i
de `string` alıyor.

Laboratuvar aynı başlık aramasını ve aynı güncellemeyi bu yollarla yazıp dört girdiyle çalıştırıyor:

| Girdi | Değer |
|---|---|
| Sıradan başlık | `Laboratuvar yazısı #00007` |
| Kesme işaretli başlık | `EF Core'da Ham SQL` |
| Koşulu genişleten girdi | `x' OR '1'='1` |
| Peş peşe komut | `x'; UPDATE [Blogs] SET [ViewCount] = -1; --` |

Tabloda 10.000 yazı var ve başlıkları benzersiz. Her senaryo geri alınan bir işlemin içinde çalışıyor. İşlem önce
42 numaralı yazının başlığını LINQ'ten üretilen bir `ExecuteUpdate` ile `EF Core'da Ham SQL` yapıyor. Ardından tohumda
`ViewCount = -1` olan satır bulunmadığını denetliyor. 17. senaryoda işlem ayrıca 99 numaralı yazının başlığını `@p0`
yapıyor. Ölçülen birim "Satır": sorgunun döndürdüğü ya da değiştirdiği
`Blogs` satırı. Doğru bir başlık araması başlığı tutan tek satırı döndürür. Saldırı girdisinde hiçbir satır
döndürmez, hiçbir satırı değiştirmez.

Beklentiler ilk çalıştırmadan önce yazıldı:

- **Değer metne yapıştırılırsa** sıradan başlık 1 satır bulur. Kesme işaretli başlıktaki tek tırnak metni erken
  kapatır ve sorgu derlenmez. `x' OR '1'='1` koşulu her satır için doğru yapar, yani 10.000. Peş peşe komut aynı
  toplu komutta ikinci bir deyim olarak çalışır ve 10.000 satırı işaretler.
- **Değer parametreye giderse** kesme işareti değerin parçasıdır ve yazı bulunur. Saldırı girdileri birer başlık
  değeridir; bu başlıkta yazı olmadığı için 0 döner.
- **`'{0}'`:** `FromSqlRaw`'ın yer tutucusu tırnak içine yazılırsa `@p0` adı bir metin sabitinin içinde kalır.
  Koşul, başlığı `@p0` olan yazıyı arar: sıradan başlıkla sonuç 0 (10). Tabloda başlığı `@p0` olan bir yazı varken,
  hiçbir yazının başlığı olmayan bir argümanla sonuç 1 (17).
- **`ORDER BY {kolon}`:** Parametre bir değer taşır, sütun adı taşımaz. SQL Server `ORDER BY @p0`'ı reddeder.

## Kanıt

```text
Senaryo                                                               Satır  Beklenen      Süre     Bellek  Sonuç
───────────────────────────────────────────────────────────────────  ──────  ─────────  ───────  ─────────  ─────
1) FromSqlRaw, interpolasyon — sıradan başlık                             1  = 1          82 ms     1,6 MB  GEÇTİ
2) FromSqlRaw, interpolasyon — kesme işaretli başlık                      0  = 0          60 ms     340 KB  GEÇTİ
3) FromSqlRaw, interpolasyon — x' OR '1'='1                          10.000  = 10000      70 ms    10,7 MB  GEÇTİ
4) FromSqlRaw, önceden kurulan metin — x' OR '1'='1                  10.000  = 10000      55 ms    10,5 MB  GEÇTİ
5) FromSqlRaw, interpolasyon — peş peşe komut, değişen satır         10.000  = 10000      53 ms     330 KB  GEÇTİ
6) FromSql — kesme işaretli başlık                                        1  = 1          10 ms     320 KB  GEÇTİ
7) FromSql — x' OR '1'='1                                                 0  = 0           4 ms     146 KB  GEÇTİ
8) FromSql — peş peşe komut, değişen satır                                0  = 0           5 ms     155 KB  GEÇTİ
9) FromSqlRaw, {0} yer tutucusu — kesme işaretli başlık                   1  = 1           4 ms     146 KB  GEÇTİ
10) FromSqlRaw, tırnak içinde N'{0}' — sıradan başlık                     0  = 0           9 ms     319 KB  GEÇTİ
11) Dapper, interpolasyon — x' OR '1'='1                             10.000  = 10000      99 ms     1,7 MB  GEÇTİ
12) Dapper, @Baslik parametresi — x' OR '1'='1                            0  = 0          15 ms     166 KB  GEÇTİ
13) ExecuteSqlRaw, interpolasyon — x' OR '1'='1, etkilenen satır     10.000  = 10000      31 ms     130 KB  GEÇTİ
14) ExecuteSql — x' OR '1'='1, etkilenen satır                            0  = 0          13 ms     131 KB  GEÇTİ
15) FromSql, ORDER BY {kolon} — sütun adı parametrede                     0  = 0           6 ms     338 KB  GEÇTİ
16) FromSqlRaw, kapalı kümeden sütun adı — ilk 10 yazı                   10  = 10         15 ms     326 KB  GEÇTİ
17) FromSqlRaw, tırnak içinde N'{0}' — başlığı @p0 olan yazı varken       1  = 1           7 ms     220 KB  GEÇTİ
```

Hata beklenen iki senaryo yalnızca beklenen SQL Server hatası gelirse 0 sayılıyor. Hata gelmezse ya da başka bir
hata gelirse laboratuvar istisnayla düşüyor. Çalıştırmanın sonunda yakalanan hatalar basılıyor:

| Senaryo | Hata |
|---|---|
| 2 | `102` Incorrect syntax near 'da'. · `105` Unclosed quotation mark after the character string |
| 15 | `1008` The SELECT item identified by the ORDER BY number 1 contains a variable as part of the expression identifying a column position. |

Peş peşe komut senaryolarında (5 ve 8) tabloya yazılan sayı, sorgudan sonra aynı işlemin içinde `ViewCount = -1`
olan satırların sayısı. Okuma sorgusunun kendi döndürdüğü satır da her çalıştırmada denetleniyor: ikisinde de 0
bekleniyor, başka bir sayı gelirse laboratuvar istisnayla düşüyor. 11 çalıştırmanın 11'inde ikisi de 0 döndürdü.

**17. senaryo ilk sürümde yoktu.** Denetimde 10. senaryonun 0'ının yer tutucunun `@p0` adına dönüştüğünü tek başına
kanıtlamadığı söylendi; 0, başka bir adla da çıkardı. 17 bu yüzden eklendi ve beklentisi çalıştırmadan önce
yazıldı. Argüman hiçbir yazının başlığı değil; değer metne yazılsaydı ya da ad başka olsaydı sonuç 0 olurdu.
Öteki on altı senaryonun beklentisi ilk çalıştırmadan önce yazıldı ve değişmedi.

## Derleme uyarıları

`dotnet build` bu projede iki uyarı veriyor, ikisi de EF1002:

| Satır | Çağrı | Uyarı |
|---|---|---|
| `Sorgular.cs:18` | `FromSqlRaw($"... N'{baslik}'")` (1, 2, 3, 5) | EF1002 |
| `Sorgular.cs:47` | `ExecuteSqlRawAsync($"... N'{baslik}'")` (13) | EF1002 |

Aynı SQL'i üreten şu üç çağrı uyarı almıyor:

- Interpolasyonu önce bir değişkene yazan `RawHazirMetinAsync` (4). 3 ile aynı 10.000 satırı döndürüyor.
- Dapper'ın interpolasyonlu `QueryAsync`'i (11).
- Sütun adını kapalı kümeden seçip birleştiren `IlkOnSql` (16).

Çözümleyici çağrının argümanında interpolasyon ya da birleştirme görüp görmediğine bakıyor, değerin nereden
geldiğine bakmıyor.

## Okuma notları

- **Mutlu yol testi açığı göstermiyor.** Değeri metne yapıştıran sorgu sıradan başlıkla doğru satırı buldu (1).
  Aynı kod kesme işaretli bir başlığı hiç bulamadı (2). Türkçede özel adın ekini ayıran kesme işareti sıradan bir
  karakter: `EF Core'da`, `ASP.NET'in`.
- **Saldırı girdisi bütün tabloyu getirdi ve değiştirdi.** `x' OR '1'='1` aramada 10.000 satırın 10.000'ini
  döndürdü (3). Güncellemede de 10.000'ini değiştirdi (13). Peş peşe komut bir okuma sorgusunun arkasına bir UPDATE
  ekledi; okuma hiçbir satır döndürmezken UPDATE 10.000 satırı değiştirdi (5).
- **Uyarının görmediği aynı açık.** Interpolasyon önce bir değişkene yazılınca EF1002 susuyor; sonuç 3 ile aynı
  (4). Dapper'da böyle bir uyarı yok (11).
- **Açık `FromSqlRaw`'ın kendisinde değil.** Argüman ayrı verilince `{0}` parametreye dönüştü ve kesme işaretli
  başlık bulundu (9). Aynı yer tutucu tırnak içine yazılınca var olan yazı bulunamadı (10). O sorgu başlığı `@p0`
  olan yazıyı buldu (17).
- **Parametre her değer için çözüm, her parça için değil.** Sütun adını parametreye koyan sorguyu SQL Server
  1008 ile reddetti (15). Sütun adı koddaki kapalı bir kümeden seçilince sorgu 10 satır döndürdü (16).

## Çalıştır

```powershell
dotnet run --project Labs/Lab_61_RawSqlInjection
```

Veritabanı gerekir. Bağlantı dizesi depo kökündeki `Directory.Build.props`'ta anlatılan ortak secret deposundan ya
da `FTLABS_ConnectionStrings__LabsConnection` ortam değişkeninden okunur. İlk çalıştırma tohum verisini kurar.

## Neden bu sayılar sabit

Her senaryo kendi kapsamında yeni bir `LabsDbContext` alıyor ve `DataSandbox.RollbackAsync` içinde çalışıyor.
Başlık değişikliği, `ExecuteSqlRaw` güncellemesi ve peş peşe komutun UPDATE'i işlemle birlikte geri alınıyor.
Dapper sorguları da aynı işleme bağlanıyor. Bir sonraki senaryo, tohumda işaretli satır bulursa istisnayla
düşüyor. Böylece geri almanın tutmadığı bir çalıştırma sayı üretmeden duruyor. Girdiler sabit metinler,
tohum sabit tohumlu bir `Random` ile kuruluyor. Ölçülen şey satır sayısı; saat ya da zamanlama sonuca girmiyor.
Laboratuvar EF Core 10.0.16, Microsoft.Data.SqlClient 6.1.8, Dapper 2.1.35 ve SQL Server 2022 (16.0) üzerinde
on yedi senaryoyla 11 kez çalıştırıldı ve 11'inde de aynı on yedi sayıyı verdi.
