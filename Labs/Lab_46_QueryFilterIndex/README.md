# Lab_46 — İndeks: Küresel Süzgeç Sorguya Ne Ekliyor

İlgili yazı: [#46 — İndeks](https://blog.furkantural.com/Home/Post/46)

Bu yazının iki laboratuvarı var. İkisi de SQL Server'ın sorgu için okuduğu sayfayı sayıyor ama farklı bir soruyu
cevaplıyor:

| Laboratuvar | Soru |
|---|---|
| [Lab_46_IndexSeek](../Lab_46_IndexSeek) | Tarih sütununda indeks varken tarih aralığı sorgusu ne zaman indeksi kullanıyor |
| **Lab_46_QueryFilterIndex** (bu) | Küresel sorgu süzgecinin eklediği `IsDeleted`/`IsActive` koşulu indeksi nasıl etkiliyor |

## İddia

Tabloda 50.000 günlük kaydı var, her gün 100 kayıt; her 20. kayıt silinmiş, 47.500 kayıt canlı. Varlığın küresel
sorgu süzgeci (`HasQueryFilter(x => !x.IsDeleted && x.IsActive)`) her sorguya `IsDeleted = 0 AND IsActive = 1`
ekliyor. Tablo üst seviyelerle birlikte 5.019 sayfa. Ölçülen şey SQL Server'ın sorgu için okuduğu 8 KB'lık sayfa
sayısı, yani mantıksal okuma. İlk iki senaryo bir yönetim panelindeki günlük listesinin ilk sayfasını, kalan dört
senaryo bir aylık özeti okuyor.

## Kanıt

```text
Senaryo                                                                     Okuma  Beklenen      Süre     Bellek  Sonuç
─────────────────────────────────────────────────────────────────────────  ──────  ─────────  ───────  ─────────  ─────
1) İndeks yok — tarihe göre ilk sayfa (20 kayıt), bütün sütunlar            5.273  ≥ 5019       88 ms     326 KB  GEÇTİ
2) Tarih indeksi — tarihe göre ilk sayfa, bütün sütunlar                       76  68–91         4 ms     284 KB  GEÇTİ
3) Tarih + INCLUDE (Seviye) — bir ay, Tarih ve Seviye (2.945 canlı satır)   5.020  5019–5021    22 ms     1,1 MB  GEÇTİ
4) Tarih + INCLUDE (Seviye) — bir ay, IgnoreQueryFilters()                     17  14–17         6 ms     1,1 MB  GEÇTİ
5) Tarih + INCLUDE (Seviye, IsDeleted, IsActive) — bir ay                      17  15–18         6 ms     1,1 MB  GEÇTİ
6) Tarih + INCLUDE (Seviye) WHERE IsDeleted = 0 AND IsActive = 1 — bir ay      16  14–17        14 ms     1,1 MB  GEÇTİ
```

Okuma notları:

- **1 ve 2, listenin ilk sayfası.** EF Core `OrderByDescending(g => g.Tarih).Skip(0).Take(20)` sorgusunu şuna
  çevirdi:

  ```sql
  SELECT [l].[Id], [l].[IsActive], [l].[IsDeleted], [l].[Kaynak], [l].[Mesaj], [l].[Seviye], [l].[Tarih]
  FROM [Lab46_SuzgecGunlukler] AS [l]
  WHERE [l].[IsDeleted] = CAST(0 AS bit) AND [l].[IsActive] = CAST(1 AS bit)
  ORDER BY [l].[Tarih] DESC
  OFFSET @p ROWS FETCH NEXT @p0 ROWS ONLY
  ```

- **1, indeks yoksa 20 kayıt için bütün tablo okunuyor.** 47.500 canlı kayıt okunup tarihe göre sıralandı. Sıralama
  paralel bir planla koştu; bu makinede 12 iş parçacığı sayfa aralıklarını paylaşırken üst seviyeleri yeniden okudu
  ve okuma 5.273 oldu. Aynı sorgu tek iş parçacığıyla (`MAXDOP 1`, yalnızca tanı için) 5.020 okuyor. Fazlalık
  çekirdek sayısına bağlı; değişmeyen kısım bütün tablonun okunması.
- **2, tarih indeksiyle ilk sayfa ucuz.** İndeks sondan geriye okundu (`ORDERED BACKWARD`). En yeni 22 kayıt
  incelendi; 2'si silinmiş çıktı ve bunu görmek için de kümelenmiş indekse erişmek gerekti. 22 erişim × 3 sayfa = 66,
  indeksin kendisi 2 sayfa, kalan 8 okuma sıradaki erişimlerin önceden okunması (`WITH ORDERED PREFETCH`). Ön
  getirme kapatılınca (izleme bayrağı 8744, yalnızca tanı için) aynı sorgu 68 okuyor.
- **3, süzgeç kapsayan indeksi kapsamaz hâle getirdi.** Sorgu yalnızca `Tarih` ve `Seviye` istedi ve
  `(Tarih) INCLUDE (Seviye)` ikisini de taşıyor. Ama süzgeç `IsDeleted` ve `IsActive` koşulunu ekledi; ikisi
  indekste yok. 3.100 erişim yerine bütün tablo tarandı.
- **4, süzgeci kaldırmak okumayı düşürüyor ama sonucu bozuyor.** `IgnoreQueryFilters()` ile indeks kapsadı ve
  17 sayfa okundu; dönen 3.100 satırın 155'i silinmiş kayıt.
- **5, süzgeç sütunlarını indekse eklemek.** `(Tarih) INCLUDE (Seviye, IsDeleted, IsActive)` ile ayın bütün
  girdileri okundu, silinmişler indeksin içinde elendi. EF Core karşılığı
  `HasIndex(g => g.Tarih).IncludeProperties(g => new { g.Seviye, g.IsDeleted, g.IsActive })`.
- **6, süzülmüş indeks.** `(Tarih) INCLUDE (Seviye) WHERE IsDeleted = 0 AND IsActive = 1` yalnızca 47.500 canlı
  kaydı taşıyor. EF Core karşılığı
  `HasIndex(g => g.Tarih).IncludeProperties(g => g.Seviye).HasFilter("[IsDeleted] = 0 AND [IsActive] = 1")`.
  Süzgecin koşulu SQL'e parametre olarak değil sabit olarak yazıldığı için indeksin koşuluyla eşleşti.

Mantıksal okuma `SET STATISTICS IO ON` iletisinden alınıyor; okuyucu kapanmadan önce kalan sonuçları boşaltan komut
yakalayıcısının nedeni [Lab_46_IndexSeek](../Lab_46_IndexSeek#kanıt) okuma notlarında.

## Çalıştır

```powershell
dotnet user-secrets set "ConnectionStrings:LabsConnection" "<baglanti-dizesi>" --project .
dotnet run
```

Laboratuvar `Lab46_SuzgecGunlukler` tablosunu başta kurar, 50.000 kaydı SQL ile üretir, indeksleri senaryo sırasıyla
kurup kaldırır ve sonunda tabloyu kaldırır; ortak tohum verisine dokunmaz. Sayfa yapısını
`sys.dm_db_index_physical_stats` ile okuduğu için oturumun `VIEW DATABASE STATE` yetkisi olmalı.

## Neden bu sayılar sabit

Kayıtlar SQL içinde sıra numarasından üretilir; numarası 20'nin katı olan kayıt silinmiştir. İndeksler
`WITH (MAXDOP = 1)` ile kurulur, böylece yaprak sayısı koşudan koşuya değişmez. Her senaryonun sorgusu ayrı bir
etiket (`TagWith`) taşır. İlk sayfa senaryoları en yeni 20 canlı kaydın kimliklerini sırasıyla, ötekiler dönen satır
sayısını denetler; 4, silinmiş kayıtlar dahil 3.100 satır dönmek zorundadır.

Beklentiler sayfa yapısından şu gerekçeyle hesaplanır:

- Tarama tablonun bütün sayfalarını okur: üst seviyeler dahil sayfa sayısı ile bunun iki fazlası arası.
- Arama ve erişim: incelenen her kayıt için kümelenmiş indeksin derinliği kadar sayfa, artı indeksin derinliği.
  İncelenen kayıt sayısı veriden hesaplanır (22). Ön getirme her erişim için en fazla bir sayfa daha ekleyebilir.
- Aralık araması: aralığın girdi sayısının indeksin yaprak sayfalarına düşen payı, artı üst seviyeler. Süzülmüş
  indekste pay canlı kayıtlar üzerinden hesaplanır.

1'in beklentisi ilk yazıldığında tek iş parçacıklı bir taramaydı (5.019–5.021); ölçüm 5.273 verdi. Plan paralel
çıktı ve fazlalığın çekirdek sayısına bağlı olduğu görüldü. Beklenti bu yüzden "en az bütün tablo" oldu; sayı
beklentiye kopyalanmadı.

Süre ve bellek sütunları denetlenmez ve yazıda kullanılmaz. Laboratuvar son hâliyle üst üste beş kez koşturuldu ve
beşinde de aynı sayıları verdi.
