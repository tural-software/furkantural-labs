# Lab_55 — Sorgudaki Saat: EF Core 10 SQL'e Kaç Sunucu Saati Çağrısı Yazdı

İlgili yazı: [#55 — Sorgudaki Saat](https://blog.furkantural.com/Home/Post/55)

Bu yazının iki laboratuvarı var. İkisi de şimdiki zamanın sorguya hangi yoldan girdiğine bakıyor ama farklı şeyi sayıyor:

| Laboratuvar | Soru |
|---|---|
| [Lab_55_QueryClockRows](../Lab_55_QueryClockRows) | Uygulamanın saati 1 saat ileri alınınca sorgu süresi dolan 10 kaydın kaçını buluyor |
| **Lab_55_QueryClockSql** (bu) | EF Core SQL'e kaç sunucu saati çağrısı yazıyor |

## İddia

Laboratuvar SQL Server'da kendi üç tablosunu (`Lab55_SqlOlaylari`, `Lab55_SqlSistemSuzgecli`, `Lab55_SqlSaatSuzgecli`)
kuruyor ve bitince kaldırıyor. Her senaryo şimdiki zamanı sorguya farklı bir yoldan veriyor ve sorguyu çalıştırıyor.
Ölçülen birim "Sunucu saati": EF Core'un gönderdiği SQL'deki `GETUTCDATE()`, `GETDATE()`, `SYSUTCDATETIME()`,
`SYSDATETIMEOFFSET()` ve `SYSDATETIME()` çağrılarının sayısı. Komutları bir `DbCommandInterceptor` yakalıyor. 0, saatin
sorguya istemciden parametre olarak gittiği anlamına geliyor.

## Kanıt

```text
Senaryo                                                                       Sunucu saati  Beklenen      Süre     Bellek  Sonuç
────────────────────────────────────────────────────────────────────────────  ────────────  ─────────  ───────  ─────────  ─────
1) Uygulama saati değişkene alındı                                                       0  = 0          49 ms     1,1 MB  GEÇTİ
2) Sorgunun içinde saat.UtcNow                                                           0  = 0          55 ms     150 KB  GEÇTİ
3) Sorgunun içinde TimeProvider.GetUtcNow()                                              0  = 0           8 ms     169 KB  GEÇTİ
4) DateTime.UtcNow                                                                       1  = 1           8 ms     142 KB  GEÇTİ
5) DateTime.Now                                                                          1  = 1           4 ms     142 KB  GEÇTİ
6) DateTime.Today                                                                        1  = 1           6 ms     145 KB  GEÇTİ
7) DateTimeOffset.UtcNow                                                                 1  = 1           8 ms     148 KB  GEÇTİ
8) DateTimeOffset.Now                                                                    1  = 1           4 ms     142 KB  GEÇTİ
9) DateTime.UtcNow.AddMinutes(-30)                                                       1  = 1          10 ms     167 KB  GEÇTİ
10) Aynı sorguda iki kez DateTime.UtcNow                                                 2  = 2           6 ms     146 KB  GEÇTİ
11) Projeksiyonda DateTime.UtcNow                                                        1  = 1           9 ms     154 KB  GEÇTİ
12) ExecuteUpdateAsync, SetProperty(x => x.Guncelleme, DateTime.UtcNow)                  0  = 0          36 ms     204 KB  GEÇTİ
13) ExecuteUpdateAsync, SetProperty(x => x.Guncelleme, x => DateTime.UtcNow)             1  = 1          14 ms     126 KB  GEÇTİ
14) Küresel sorgu süzgecinde DateTime.UtcNow                                             1  = 1           7 ms     142 KB  GEÇTİ
15) Küresel sorgu süzgecinde context'in uygulama saati                                   0  = 0           8 ms     159 KB  GEÇTİ
```

Sayının yanında laboratuvar her senaryoda hangi fonksiyonların yazıldığını sırasıyla denetliyor; tutmazsa süreç
istisnayla düşüyor. Yazılanlar:

| Senaryo | Fonksiyon |
|---|---|
| 4, 9, 10, 11, 13, 14 | `GETUTCDATE()` |
| 5, 6 | `GETDATE()`; 6'da `CONVERT(date, GETDATE())` |
| 7 | `SYSUTCDATETIME()` |
| 8 | `SYSDATETIMEOFFSET()` |

## Okuma notları

- **Beş üye istemcide hesaplanmıyor.** `DateTime.Now`, `DateTime.UtcNow`, `DateTime.Today`, `DateTimeOffset.Now` ve
  `DateTimeOffset.UtcNow`, EF Core'un `EvaluatableExpressionFilter`'ında istemcide hesaplanmayan üyeler olarak sayılıyor;
  SQL Server sağlayıcısı onları `SqlServerDateTimeMemberTranslator` ile sunucu fonksiyonlarına çeviriyor (4–8). Üzerlerine
  yapılan aritmetik de sunucuda kalıyor (9); her kullanım ayrı bir çağrı (10).
- **`Now` ve `Today` sunucunun yerel saatini okuyor.** `GETDATE()` ve `CONVERT(date, GETDATE())` veritabanı sunucusunun
  saat dilimine bağlı (5, 6). Bu laboratuvar onları yalnızca SQL metni olarak sayıyor; sonuçları saat dilimine göre
  değiştiği için kayıt sayılmadı.
- **Projeksiyon da sunucuda.** `Select` içindeki `DateTime.UtcNow`, SELECT listesine `GETUTCDATE()` olarak yazıldı (11).
- **Uygulamanın saatinden okunan değer SQL'e hiç fonksiyon yazdırmıyor.** Değişken (1), sorgunun içinde `saat.UtcNow`
  (2) ve `TimeProvider.GetUtcNow()` (3) parametre olarak gitti. Süzgeç context'in saatine bağlanınca da öyle (15).
- **EF Core 10'da `ExecuteUpdateAsync`'in değer biçimi saati istemcide okuyor.** EF Core 10'da `ExecuteUpdateAsync`
  setter'ları bir `Action<UpdateSettersBuilder<T>>` olarak alıyor; `SetProperty(x => x.Guncelleme, DateTime.UtcNow)`
  biçiminde değer C#'ta hesaplanıp parametre oldu (12). Değer bir ifade olarak verilince
  (`x => DateTime.UtcNow`) SET'e `GETUTCDATE()` yazıldı (13). EF Core 9'da aynı metot bir
  `Expression<Func<SetPropertyCalls<T>, SetPropertyCalls<T>>>` alıyordu; değer biçimi de ifade ağacının içinde kaldığı
  için kaynağa göre `GETUTCDATE()` olarak çevrilirdi. EF Core 9 ile ölçülmedi.
- **Beklentim bir senaryoda yanlış çıktı.** 12. senaryo ilk yazıldığında `ExecuteUpdateAsync`'in EF Core 9'daki imzasına
  göre 1 bekliyordu ve 0 ölçüldü. Nedeni EF Core 10.0.16 kaynağında bulundu (`UpdateSettersBuilder<TSource>.SetProperty`
  değeri `Expression.Constant` olarak sarıyor ve parametreye çevriliyor); beklenti bu gerekçeyle düzeltildi ve ifade
  biçimi ayrı senaryo (13) olarak eklendi.

## Çalıştır

```powershell
dotnet run --project Labs/Lab_55_QueryClockSql
```

SQL Server gerekir; bağlantı dizesi `ConnectionStrings:LabsConnection` (user-secrets ya da
`FTLABS_ConnectionStrings__LabsConnection`). Laboratuvar kendi tablolarını kurar ve bitince kaldırır.

## Neden bu sayılar sabit

Sayı yalnızca EF Core'un SQL'i nasıl ürettiğine bağlı; verinin içeriği, saat dilimi ve zamanlama sonucu değiştirmiyor.
EF Core 10.0.16 ve SQL Server üzerinde laboratuvar 20 kez çalıştırıldı ve 20'sinde de aynı on beş sayıyı verdi.
