# Lab_51 — TimeProvider: Saat 1 Saat İleri Alındı, 10 Dakikalık 10 Bekleyişin Kaçı Bitti

İlgili yazı: [#51 — TimeProvider](https://blog.furkantural.com/Home/Post/51)

Bu yazının iki laboratuvarı var. İkisi de sahte bir saati ileri alıyor ama farklı şeyi sayıyor:

| Laboratuvar | Soru |
|---|---|
| **Lab_51_TimeProviderWaits** (bu) | Saat 1 saat ileri alınınca 10 dakikalık 10 bekleyişin kaçı bitiyor |
| [Lab_51_TimeProviderWorker](../Lab_51_TimeProviderWorker) | 10 dakikada bir çalışan bir işçi, saat 1 saat ileri alınınca kaç tur atıyor |

## İddia

Her senaryo aynı türden 10 bekleyiş kuruyor; her biri 10 dakika sonra bitmeli. Sonra iki sahte saat birden 1 saat
ileri alınıyor:

- `SahteSaat`: projelerde sık görülen `IClock` biçiminde, yalnızca `UtcNow` döndüren bir arayüzün test sahtesi.
- `FakeTimeProvider`: `Microsoft.Extensions.TimeProvider.Testing` paketindeki, .NET'in `TimeProvider` soyutlamasının
  test sahtesi. 10. senaryo dışında `Advance(1 saat)` ile ileri alınıyor.

Saatler ileri alındıktan sonra gerçek zamanda 100 ms bekleniyor ve bekleyişler sayılıyor. Ölçülen birim "Biten":
saatin ileri alınmasıyla biten bekleyiş. Bir son tarih denetiminde "bitti", son tarihin geçmiş görünmesi demek.

## Kanıt

```text
Senaryo                                                                  Biten  Beklenen      Süre     Bellek  Sonuç
──────────────────────────────────────────────────────────────────────  ──────  ─────────  ───────  ─────────  ─────
1) Sahte IClock — UtcNow >= son tarih                                       10  = 10        112 ms      18 KB  GEÇTİ
2) Sahte IClock — Task.Delay(son tarih - UtcNow)                             0  = 0         107 ms      13 KB  GEÇTİ
3) Task.Delay(10 dk, zaman)                                                 10  = 10        110 ms       6 KB  GEÇTİ
4) SemaphoreSlim.WaitAsync(10 dk)                                            0  = 0         110 ms      10 KB  GEÇTİ
5) SemaphoreSlim.WaitAsync + new CancellationTokenSource(10 dk, zaman)      10  = 10        108 ms      56 KB  GEÇTİ
6) Task.WaitAsync(10 dk)                                                     0  = 0         108 ms       7 KB  GEÇTİ
7) Task.WaitAsync(10 dk, zaman)                                             10  = 10        110 ms      13 KB  GEÇTİ
8) Stopwatch.GetElapsedTime >= 10 dk                                         0  = 0         109 ms       2 KB  GEÇTİ
9) zaman.GetElapsedTime >= 10 dk                                            10  = 10        107 ms       2 KB  GEÇTİ
10) AdjustTime(+1 saat) — Task.Delay(10 dk, zaman)                           0  = 0         109 ms       7 KB  GEÇTİ
```

Sayının yanında laboratuvar şunları da denetliyor; tutmazsa senaryo istisnayla düşüyor:

| Senaryo | Biten bekleyiş nasıl bitti |
|---|---|
| 3 | başarıyla (`RanToCompletion`) |
| 5 | iptalle (`Canceled`) |
| 7 | `TimeoutException` ile (`Faulted`) |

Her senaryonun sonunda iki saatin de tam 1 saat ileride olduğu da denetleniyor. 10. senaryoda `AdjustTime`'dan sonra
`GetUtcNow()` 1 saat ileride, bekleyişler ise bitmemiş.

## Okuma notları

- **`IClock` saati okuyan kodu sahteler, bekleyen kodu sahtelemez.** 1. senaryoda son tarihi `UtcNow` ile denetleyen
  10 kodun 10'u saatin ileri gittiğini gördü. 2. senaryoda süre aynı sahte saatten hesaplandı ama bekleme
  `Task.Delay` ile gerçek saate kuruldu; 10'unun hiçbiri bitmedi. Arayüz "şimdi kaç" sorusunu soyutluyor; "10 dakika
  sonra uyandır" isteği arayüzün dışında kalıyor.
- **`TimeProvider` iki soruyu birden soyutluyor.** Saat okuma (`GetUtcNow`), zamanlayıcı (`CreateTimer`) ve zaman damgası
  (`GetTimestamp`) aynı nesneden geliyor. `Task.Delay`, `Task.WaitAsync`, `CancellationTokenSource` ve `PeriodicTimer`
  sağlayıcıyı parametre olarak alan aşırı yüklemelere sahip. Sağlayıcı verildiğinde (3, 5, 7, 9) 10 bekleyişin 10'u
  bitti; verilmediğinde (4, 6, 8) hiçbiri bitmedi.
- **Her bekleme API'sinin `TimeProvider` alan bir biçimi yok.** `SemaphoreSlim.WaitAsync(TimeSpan, …)` zaman aşımını
  gerçek saatle sayıyor (4). Aynı zaman aşımı, sağlayıcıya bağlı bir `CancellationTokenSource` ile verildiğinde (5)
  bekleme sahte saatle bitti; sonuç `false` dönüşü değil iptal oldu, çağıran kodun bunu ayrıca karşılaması gerekiyor.
- **`Stopwatch` sahte saati görmüyor.** Geçen süreyi `Stopwatch` ile ölçen kod (8) yaklaşık 100 ms gördü; aynı ölçüm
  `TimeProvider.GetTimestamp` ve `GetElapsedTime` ile yapıldığında (9) 1 saat gördü.
- **`AdjustTime` zamanı ilerletmez, saati ayarlar.** 10. senaryoda `GetUtcNow()` 1 saat ileri gitti ama
  `FakeTimeProvider` bekleyen zamanlayıcıların uyanma anlarını da 1 saat kaydırdı; 10 bekleyişin hiçbiri bitmedi.
  Bu, sistem saatinin elle ya da NTP ile değişmesinin taklidi: gerçek zamanlayıcılar da saat ayarına değil geçen
  süreye bakar. Zamanın geçmesini isteyen test `Advance` ya da `SetUtcNow` kullanır.

## Çalıştır

```powershell
dotnet run --project Labs/Lab_51_TimeProviderWaits
```

Veritabanı gerekmez.

## Neden bu sayılar sabit

`FakeTimeProvider.Advance` önce saati ilerletiyor, sonra süresi dolan zamanlayıcıları çağıranın iş parçacığında,
sırayla çağırıyor; çağrı döndüğünde sahte saate bağlı her bekleyiş bitmiş oluyor. Gerçek saate bağlı bekleyişlerin
süresi 10 dakika, laboratuvarın beklediği gerçek süre 100 ms; aradaki fark bir makinede sonucu değiştirecek kadar
küçük değil. Laboratuvar 20 kez çalıştırıldı ve 20'sinde de aynı on sayıyı verdi.
