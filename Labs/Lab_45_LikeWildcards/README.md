# Lab_45 — LIKE Araması: Joker Karakterler

İlgili yazı: [#45 — LIKE Araması](https://blog.furkantural.com/Home/Post/45)

Bu yazının iki laboratuvarı var. İkisi de aramanın döndürdüğü satırı sayıyor ama farklı bir soruyu
cevaplıyor:

| Laboratuvar | Soru |
|---|---|
| **Lab_45_LikeWildcards** (bu) | Aranan metin `%`, `_`, `[` ya da `\` içerince kaç satır dönüyor |
| [Lab_45_SearchCollation](../Lab_45_SearchCollation) | Aynı `Contains` farklı harmanlamalarda ve bellekte kaç satır buluyor |

## İddia

Tabloda 100 başlık var; `Baslik` sütununun harmanlaması `SQL_Latin1_General_CP1_CI_AS`. Başlıkların 3'ünde
`%`, 4'ünde `_`, 1'inde `[Authorize]`, 1'inde `C:\Temp` geçiyor; ters bölü yalnızca bu sonuncusunda var.
Kullanıcının arama kutusuna yazdığı metin bu karakterlerden birini içerdiğinde dönen satır sayısı aramanın nasıl
kurulduğuna bağlı. Doğru arama yalnızca metni gerçekten içeren başlıkları döndürür.

## Kanıt

```text
Senaryo                                                        Satır  Beklenen      Süre     Bellek  Sonuç
────────────────────────────────────────────────────────────  ──────  ─────────  ───────  ─────────  ─────
1) EF Core Contains("%")                                           3  = 3          31 ms     706 KB  GEÇTİ
2) EF.Functions.Like, kaçışsız desen, aranan = "%"               100  = 100        70 ms     263 KB  GEÇTİ
3) Dapper LIKE '%' + @Aranan + '%', aranan = "%"                 100  = 100        32 ms     215 KB  GEÇTİ
4) EF Core Contains("_")                                           4  = 4           3 ms      80 KB  GEÇTİ
5) EF.Functions.Like, kaçışsız desen, aranan = "_"               100  = 100         1 ms     101 KB  GEÇTİ
6) EF Core Contains("[Authorize]")                                 1  = 1           1 ms      79 KB  GEÇTİ
7) EF.Functions.Like, kaçışsız desen, aranan = "[Authorize]"     100  = 100         1 ms      99 KB  GEÇTİ
8) Dapper LIKE '%' + @Aranan + '%', aranan = "C:\Temp"             1  = 1          10 ms      69 KB  GEÇTİ
9) Ters bölüyle kaçışlandı, ESCAPE yok, aranan = "%"               1  = 1           3 ms      82 KB  GEÇTİ
10) Ters bölüyle kaçışlandı, ESCAPE yok, aranan = "C:\Temp"        0  = 0           1 ms      69 KB  GEÇTİ
11) Ters bölüyle kaçışlandı + ESCAPE '\', aranan = "%"             3  = 3           1 ms      75 KB  GEÇTİ
12) Ters bölüyle kaçışlandı + ESCAPE '\', aranan = "C:\Temp"       1  = 1           0 ms      70 KB  GEÇTİ
13) EF.Functions.Like(y.Baslik, desen, kacis), aranan = "_"        4  = 4           3 ms     141 KB  GEÇTİ
14) Köşeli parantezle kaçışlandı, aranan = "[Authorize]"           1  = 1           1 ms      70 KB  GEÇTİ
```

Okuma notları:

- **1, 4 ve 6, EF Core `Contains` metni kaçışlıyor.** Aranan metin parametreye konmadan önce C# tarafında
  kaçışlanıyor ve sorguya `ESCAPE` bildirimi ekleniyor:

  ```sql
  DECLARE @aranan_contains nvarchar(200) = N'%\%%';

  SELECT [l].[Id]
  FROM [Lab45_JokerYazilar] AS [l]
  WHERE [l].[Baslik] LIKE @aranan_contains ESCAPE N'\'
  ```

- **2, 5 ve 7, `EF.Functions.Like` deseni olduğu gibi gönderiyor.** `$"%{aranan}%"` ile kurulan desenler `N'%%%'`,
  `N'%_%'` ve `N'%[Authorize]%'` oldu. `%` her şeye, `_` tek bir herhangi karaktere uyar; `[Authorize]` ise
  A, u, t, h, o, r, i, z, e harflerinden birini arayan bir karakter kümesidir. Her başlıkta `a` ya da `e`
  geçtiği için üçü de 100 satır döndürdü.
- **3, parametre deseni korumuyor.** `LIKE '%' + @Aranan + '%'` enjeksiyona kapalı. Ama birleştirme SQL
  tarafında yapıldığı için parametrenin değeri yine desenin parçası; sonuç 2 ile aynı.
- **8, joker yoksa kaçışsız arama doğru.** `C:\Temp` jokersiz bir metin. `ESCAPE` bildirilmediği sürece ters
  bölü sıradan bir karakter ve doğru satır geldi.
- **9 ve 10, yarım düzeltme.** Metin ters bölüyle kaçışlandı ama sorguya `ESCAPE '\'` yazılmadı. 9'da desen
  `%\%%` oldu: ters bölü sıradan karakter, ardındaki `%` yine joker. Ters bölü içeren tek başlık geldi, `%`
  içeren 3 başlığın hiçbiri gelmedi. 10'da desen iki ters bölü aradı ve 8'de doğru çalışan arama 0 satıra
  düştü.
- **11, 12 ve 13, kaçış ve bildirim birlikte.** Aynı desenler `ESCAPE '\'` ile gönderildiğinde doğru satırlar
  geldi. EF Core'da aynı şey `EF.Functions.Like(sütun, desen, "\\")` ile yapılıyor; sorgu
  `LIKE @desen ESCAPE @kacis` oluyor.
- **14, köşeli parantezle kaçış.** `[` yerine `[[]`, `%` yerine `[%]`, `_` yerine `[_]` yazıldığında `ESCAPE`
  bildirmeye gerek kalmıyor; `]` küme dışında zaten sıradan karakter.

## Çalıştır

```powershell
dotnet user-secrets set "ConnectionStrings:LabsConnection" "<baglanti-dizesi>" --project .
dotnet run
```

Laboratuvar `Lab45_JokerYazilar` tablosunu başta kurar, 100 başlığı ekler ve sonunda tabloyu kaldırır; ortak
tohum verisine dokunmaz.

## Neden bu sayılar sabit

Başlıklar koddan üretilir ve kimlikler elle verilir. Sütunun harmanlaması tabloyu kuran SQL'de yazılıdır,
sunucunun varsayılanına bağlı değildir. Laboratuvar ölçüme başlamadan tohum verisini denetler: her metnin kaç
başlıkta geçtiği ve her başlıkta `a` ya da `e` bulunduğu doğrulanmazsa fırlatır.

Beklentiler ölçümden değil şu gerekçeden gelir ve koda gömülüdür:

- Doğru kurulan arama, metni içeren başlık sayısı kadar satır döndürür: `%` için 3, `_` için 4, `[Authorize]`
  ve `C:\Temp` için 1.
- `%%%` ve `%_%` her başlığa uyar; `[Authorize]` kümesi her başlıktaki `a` ya da `e` harfine uyar → 100.
- `ESCAPE` bildirilmeyen desende ters bölü hiçbir karakteri kaçışlamaz: `%\%%` ters bölü içeren başlığa uyar
  → 1. İki ters bölü içeren başlık yoktur → 0.

9'un beklentisi ilk yazıldığında 0'dı; ters bölünün `%` işaretini düz metne çevireceği varsayılmıştı. İlk koşu 1
verdi ve gerekçe düzeltildi: bildirim olmadan ters bölü yalnızca kendisini temsil eder.

Senaryolar yalnızca sayıyı değil hangi satırların geldiğini de denetler. Doğru sonuç vermesi beklenen her
senaryo metni içeren başlıkların kimliklerini birebir döndürmek, 9 da yalnızca ters bölü içeren başlığı
döndürmek zorundadır; tutmazsa laboratuvar fırlatır.

Süre ve bellek sütunları denetlenmez ve yazıda kullanılmaz. Laboratuvar son hâliyle üst üste beş kez
koşturuldu ve beşinde de aynı sayıları verdi.
