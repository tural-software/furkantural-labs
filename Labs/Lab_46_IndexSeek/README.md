# Lab_46 — İndeks: Tarih Aralığı Sorgusu Kaç Sayfa Okuyor

İlgili yazı: [#46 — İndeks](https://blog.furkantural.com/Home/Post/46)

Bu yazının iki laboratuvarı var. İkisi de SQL Server'ın sorgu için okuduğu sayfayı sayıyor ama farklı bir soruyu
cevaplıyor:

| Laboratuvar | Soru |
|---|---|
| **Lab_46_IndexSeek** (bu) | Tarih sütununda indeks varken tarih aralığı sorgusu ne zaman indeksi kullanıyor |
| [Lab_46_QueryFilterIndex](../Lab_46_QueryFilterIndex) | Küresel sorgu süzgecinin eklediği `IsDeleted`/`IsActive` koşulu indeksi nasıl etkiliyor |

## İddia

Tabloda 50.000 günlük kaydı var, her gün 100 kayıt. Kümelenmiş indeks `Id` üzerinde; tablo 5.000 veri sayfası, üst
seviyelerle birlikte 5.019 sayfa ve 3 seviye. Sorgular kayıtları tarih aralığıyla süzüyor. Ölçülen şey SQL Server'ın
sorgu için okuduğu 8 KB'lık sayfa sayısı, yani mantıksal okuma. `Tarih` sütununda indeks olması sorgunun onu
kullanacağı anlamına gelmiyor.

## Kanıt

```text
Senaryo                                                               Okuma  Beklenen      Süre     Bellek  Sonuç
───────────────────────────────────────────────────────────────────  ──────  ─────────  ───────  ─────────  ─────
1) İndeks yok — bir gün (100 satır), bütün sütunlar                   5.020  5019–5021    84 ms     461 KB  GEÇTİ
2) Tarih indeksi — bir gün, bütün sütunlar                              317  302–403       4 ms     420 KB  GEÇTİ
3) Tarih indeksi — bir ay (3.100 satır), bütün sütunlar               5.020  5019–5021    30 ms     5,8 MB  GEÇTİ
4) Tarih indeksi — bir ay, yalnızca Tarih ve Seviye                   5.020  5019–5021    29 ms     1,1 MB  GEÇTİ
5) Tarih + INCLUDE (Seviye) — bir ay, yalnızca Tarih ve Seviye           17  14–17         6 ms     1,1 MB  GEÇTİ
6) Tarih + INCLUDE (Seviye) — bir ay, bütün sütunlar                  5.020  5019–5021    22 ms     5,8 MB  GEÇTİ
7) Tarih + INCLUDE (Seviye) — Tarih.Year ve Tarih.Month ile aynı ay     226  225–227      19 ms     1,1 MB  GEÇTİ
8) Tarih + INCLUDE (Seviye) — Tarih.Date ile aynı ay                     18  14–18         7 ms     1,1 MB  GEÇTİ
9) Tarih + INCLUDE (Seviye) — DateOnly.FromDateTime ile aynı ay          18  14–18        13 ms     1,1 MB  GEÇTİ
```

Okuma notları:

- **1, indeks yoksa her sorgu bütün tabloyu okuyor.** 100 satır için 5.020 sayfa okundu: kümelenmiş indeksin üst
  seviyeler dahil 5.019 sayfası ve bir sayfa daha.
- **2, dar aralıkta indeks kullanıldı.** Plan, `Tarih` indeksinde arama ve her satır için kümelenmiş indekste bir
  erişimden (key lookup) oluşuyor. 100 erişimin her biri kökten yaprağa 3 sayfa okuyor: 300. Gerisi indeks araması
  ve SQL Server'ın sıradaki erişimlerin sayfalarını önceden okuması (`WITH UNORDERED PREFETCH`). Ön getirme kapatılınca
  (izleme bayrağı 8744, yalnızca tanı için) aynı sorgu 303 okuyor.
- **3, geniş aralıkta indeks bırakıldı.** 3.100 erişim 9.300 sayfa ederdi; tablonun tamamı 5.019 sayfa. İyileştirici
  taramayı seçti ve sonuç indekssiz hâlle aynı oldu.
- **4, projeksiyon tek başına yetmiyor.** `Select(g => new TarihSeviye(g.Tarih, g.Seviye))` yalnızca iki sütun istiyor,
  ama `Seviye` indekste yok; her satır için yine erişim gerekiyor ve plan 3 ile aynı.
- **5, kapsayan indeks.** `(Tarih) INCLUDE (Seviye)` sorgunun istediği her şeyi taşıyor. Yalnızca ayın yaprak sayfaları
  okundu: 17 sayfa; indeksin tamamı 224 yaprak sayfa. EF Core karşılığı
  `HasIndex(g => g.Tarih).IncludeProperties(g => g.Seviye)`.
- **6, kapsayan indeks yalnızca kendi sütunlarını kapsıyor.** Aynı indeksle bütün sütunlar istenince plan 3'e döndü.
- **7, sütuna uygulanan fonksiyon aramayı kapatıyor.** EF Core `g.Tarih.Year == yil && g.Tarih.Month == ay`
  koşulunu şuna çevirdi:

  ```sql
  WHERE DATEPART(year, [l].[Tarih]) = @yil AND DATEPART(month, [l].[Tarih]) = @ay
  ```

  SQL Server her satırda fonksiyonu hesaplamak zorunda; 226 okuma, indeksin üst seviyeyle birlikte 225 sayfası ve
  bir sayfa daha. Tablo taranmadı, çünkü daha dar olan indeks de bütün satırları taşıyor.
- **8, `.Date` bir istisna.** EF Core `g.Tarih.Date >= baslangic` koşulunu `CONVERT(date, [l].[Tarih]) >= @baslangic`
  diye çevirdi ve parametreyi `datetime2` gönderdi. SQL Server tür farkını ve `date` dönüşümünü aşan bir aralık
  hesapladı (`GetRangeWithMismatchedTypes`, `GetRangeThroughConvert`) ve arama yaptı. Dönüşüm üzerinden hesaplanan
  aralık gerekenden geniş olabiliyor; 5'e göre okunan bir sayfa fazlalığın olası nedeni bu.
- **9, `DateOnly.FromDateTime` aynı sonucu veriyor.** Çeviri `CAST([l].[Tarih] AS date) >= @baslangic`, parametre
  `date`. Sonuç 8 ile aynı.

Mantıksal okuma `SET STATISTICS IO ON` iletisinden alınıyor. SqlClient, okuyucu `NextResult` çağrılmadan kapatılınca
kalan iletileri olay tetiklemeden atıyor; EF Core da `ToListAsync` sonunda okuyucuyu böyle kapatıyor. Laboratuvar bu
yüzden okuyucu kapanmadan hemen önce kalan sonuçları boşaltan bir komut yakalayıcısı (`DataReaderClosingAsync`)
kullanıyor.

## Çalıştır

```powershell
dotnet user-secrets set "ConnectionStrings:LabsConnection" "<baglanti-dizesi>" --project .
dotnet run
```

Laboratuvar `Lab46_IndeksGunlukler` tablosunu başta kurar, 50.000 kaydı SQL ile üretir, indeksleri senaryo sırasıyla
kurup kaldırır ve sonunda tabloyu kaldırır; ortak tohum verisine dokunmaz. Sayfa yapısını
`sys.dm_db_index_physical_stats` ile okuduğu için oturumun `VIEW DATABASE STATE` yetkisi olmalı.

## Neden bu sayılar sabit

Kayıtlar SQL içinde sıra numarasından üretilir: tarih, seviye, kaynak ve mesaj yalnızca numaraya bağlı. Kümelenmiş
indeks sırayla dolduğu için her sayfada 10 kayıt var. İndeksler `WITH (MAXDOP = 1)` ile kurulur; paralel kurulumda iş
parçacıkları arasındaki sınırlarda yarım sayfalar kalıyor ve yaprak sayısı koşudan koşuya bir iki sayfa oynuyordu.
Her senaryonun sorgusu ayrı bir etiket (`TagWith`) taşır, böylece bir senaryonun planı ötekinde yeniden kullanılmaz.
Her senaryo dönen satır sayısını da denetler.

Beklentiler sayfa yapısından şu gerekçeyle hesaplanır:

- Tarama indeksin bütün sayfalarını okur: üst seviyeler dahil sayfa sayısı ile bunun iki fazlası arası.
- Arama ve erişim: her erişim kümelenmiş indeksin derinliği kadar sayfa okur, arama da indeksin derinliği kadar.
  Ön getirme her erişim için en fazla bir sayfa daha ekleyebilir.
- Kapsayan indekste aralık araması: aralığın girdi sayısının indeksin yaprak sayfalarına düşen payı, artı üst
  seviyeler. 8 ve 9 için aralık her iki uçta bir gün geniş olabilir.

İlk koşuda altı senaryo kaldı ve gerekçe düzeltildi, sayılar beklentiye kopyalanmadı:

- Taramanın beklentisi yalnızca yaprak sayfaları sayıyordu (5.000); ölçüm 5.020 verdi. Sayfa yapısı okununca
  farkın üst seviyeler olduğu görüldü.
- Arama ve erişimin beklentisi ön getirmeyi hesaba katmıyordu (302–303); ölçüm 317 verdi. Plan
  `WITH UNORDERED PREFETCH` gösteriyordu ve ön getirme kapatılınca sayı 303'e indi.
- 8'in beklentisi tarama idi: `datetime2` parametresinin `CONVERT(date, ...)` üstüne örtük bir dönüşüm daha
  bindireceği ve aramayı kapatacağı varsayılmıştı. Ölçüm 18 verdi ve plan `GetRangeWithMismatchedTypes` ile arama
  gösterdi.

Süre ve bellek sütunları denetlenmez ve yazıda kullanılmaz. Laboratuvar son hâliyle üst üste beş kez koşturuldu ve
beşinde de aynı sayıları verdi.
