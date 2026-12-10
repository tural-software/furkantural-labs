# Lab_45 — LIKE Araması: Harmanlama

İlgili yazı: [#45 — LIKE Araması](https://blog.furkantural.com/Home/Post/45)

Bu yazının iki laboratuvarı var. İkisi de aramanın döndürdüğü satırı sayıyor ama farklı bir soruyu
cevaplıyor:

| Laboratuvar | Soru |
|---|---|
| [Lab_45_LikeWildcards](../Lab_45_LikeWildcards) | Aranan metin `%`, `_`, `[` ya da `\` içerince kaç satır dönüyor |
| **Lab_45_SearchCollation** (bu) | Aynı `Contains` farklı harmanlamalarda ve bellekte kaç satır buluyor |

## İddia

Tabloda 100 başlık var; `Baslik` sütununun harmanlaması `SQL_Latin1_General_CP1_CI_AS`. 12 başlıkta `.NET`,
6 başlığın başında `İstek`, 4 başlığın ortasında küçük harfle `istek` geçiyor. Başka hiçbir başlıkta bu iki
kelime, harf ya da işaret farkıyla bile geçmiyor. Senaryolar aynı `Contains` aramasını veritabanında sütunun
kendi harmanlamasıyla, `EF.Functions.Collate` ile Türkçe ve aksan duyarsız harmanlamayla, bellekte de üç ayrı
karşılaştırmayla çalıştırıyor. Ölçülen şey bulunan satır sayısı.

## Kanıt

```text
Senaryo                                                       Satır  Beklenen      Süre     Bellek  Sonuç
───────────────────────────────────────────────────────────  ──────  ─────────  ───────  ─────────  ─────
1) "net" — veritabanı, SQL_Latin1_General_CP1_CI_AS              12  = 12         27 ms     731 KB  GEÇTİ
2) "net" — bellek, Contains                                       0  = 0           0 ms      552 B  GEÇTİ
3) "net" — bellek, OrdinalIgnoreCase                             12  = 12          0 ms       1 KB  GEÇTİ
4) "istek" — veritabanı, SQL_Latin1_General_CP1_CI_AS             4  = 4          50 ms      80 KB  GEÇTİ
5) "istek" — bellek, OrdinalIgnoreCase                            4  = 4           0 ms      608 B  GEÇTİ
6) "istek" — veritabanı, Collate(Turkish_100_CI_AS)              10  = 10         25 ms     611 KB  GEÇTİ
7) "istek" — bellek, tr-TR, IgnoreCase                           10  = 10          9 ms      752 B  GEÇTİ
8) "istek" — veritabanı, Collate(Latin1_General_100_CI_AI)       10  = 10          5 ms     152 KB  GEÇTİ
9) "ISTEK" — veritabanı, SQL_Latin1_General_CP1_CI_AS             4  = 4           0 ms      79 KB  GEÇTİ
10) "ISTEK" — veritabanı, Collate(Turkish_100_CI_AS)              0  = 0           1 ms      81 KB  GEÇTİ
11) "ISTEK" — veritabanı, Collate(Latin1_General_100_CI_AI)      10  = 10          1 ms      83 KB  GEÇTİ
```

Okuma notları:

- **1 ve 2, aynı ifade iki yerde iki cevap.** `y.Baslik.Contains("net")` veritabanında 12 satır buldu: CI
  harmanlaması büyük-küçük harfi yok sayıyor. Aynı ifade bellekteki listeye uygulandığında 0 buldu:
  `string.Contains` sıralı (ordinal) karşılaştırır. Yüklemi derleyip bellekteki örneklere uygulayan bir test,
  veritabanının vereceği cevabı değil C#'ın cevabını doğrular.
- **3, bellekte büyük-küçük harfi yok saymak `net` için yetiyor.**
- **4 ve 5, `İ` ile `i` aynı harf sayılmıyor.** Bu Latin harmanlamasında `İ`, `I` harfinin noktalı biçimi;
  `İ` ile `i` arasında hem büyük-küçük harf hem işaret farkı var. CI ilkini yok sayıyor, AS (aksana duyarlı)
  ikincisini sayıyor ve `İstek` ile başlayan 6 başlık gelmiyor. Bellekte `OrdinalIgnoreCase` de aynı 4 satırı buluyor: `i` harfinin
  büyüğü `I`, `İ` ayrı bir karakter.
- **6 ve 7, Türkçe harmanlamada 10.** `Turkish_100_CI_AS` için `i` harfinin büyüğü `İ`. EF Core harmanlamayı
  sorguya şöyle yazıyor:

  ```sql
  DECLARE @aranan_contains nvarchar(200) = N'%istek%';

  SELECT [l].[Id]
  FROM [Lab45_HarmanlamaYazilar] AS [l]
  WHERE [l].[Baslik] COLLATE Turkish_100_CI_AS LIKE @aranan_contains ESCAPE N'\'
  ```

  Bellekteki karşılığı tr-TR kültürüyle `IgnoreCase` karşılaştırma.
- **8 ve 11, aksan duyarsız harmanlama ikisini de buluyor.** `Latin1_General_100_CI_AI` işaret farkını da yok
  sayıyor; noktası yok sayılan `İ`, `I` gibi davranıyor, o da `i` ile eşleşiyor. `istek` de `ISTEK` de 10 satır
  buldu.
- **9 ve 10, Türkçe harmanlamanın bedeli.** Türkçe klavyesi olmayan kullanıcı `ISTEK` yazdığında Latin
  harmanlaması küçük `istek` geçen 4 başlığı buldu, Türkçe harmanlama 0. Türkçede `I` harfinin küçüğü `ı` ve
  hiçbir başlıkta `ıstek` geçmiyor.

## Çalıştır

```powershell
dotnet user-secrets set "ConnectionStrings:LabsConnection" "<baglanti-dizesi>" --project .
dotnet run
```

Laboratuvar `Lab45_HarmanlamaYazilar` tablosunu başta kurar, 100 başlığı ekler ve sonunda tabloyu kaldırır;
ortak tohum verisine dokunmaz.

## Neden bu sayılar sabit

Başlıklar koddan üretilir ve kimlikler elle verilir. Sütunun harmanlaması tabloyu kuran SQL'de yazılıdır,
sunucunun ya da veritabanının varsayılanına bağlı değildir; diğer iki harmanlama sorgunun içinde `COLLATE` ile
verilir. Laboratuvar ölçüme başlamadan tohum verisini denetler: harf ve işaret farkları silindiğinde `net` tam
12, `istek` tam 10 başlıkta geçmelidir. Böylece aksan duyarsız harmanlamanın bulabileceği fazladan bir başlık
kalmaz.

Beklentiler ölçümden değil şu gerekçeden gelir ve koda gömülüdür:

- CI harmanlamalar ve `OrdinalIgnoreCase` `NET` ile `net` arasındaki farkı yok sayar → 12; sıralı
  karşılaştırma saymaz → 0.
- Latin harmanlamasında `İ`, `I` ile bir nokta işaretidir; AS harmanlamada `i` harfine eşit değildir. `istek`
  yalnızca küçük harfle yazılmış 4 başlığa uyar; `ISTEK` de yalnızca onlara → 4.
- Türkçe harmanlamada `i`/`İ` ve `ı`/`I` ayrı harf çiftleridir → `istek` 10, `ISTEK` 0.
- AI işaretleri yok sayar; `İ`, `I` ve `i` aynı harf olur → 10.

Senaryolar yalnızca sayıyı değil hangi başlıkların geldiğini de denetler; beklenen kimlik kümesiyle birebir aynı
değilse laboratuvar fırlatır.

Süre ve bellek sütunları denetlenmez ve yazıda kullanılmaz. Laboratuvar son hâliyle üst üste beş kez
koşturuldu ve beşinde de aynı sayıları verdi.
