# Lab_51 — TimeProvider: 10 Dakikada Bir Çalışan İşçi, Saat 1 Saat İleri Alındı, Kaç Tur Attı

İlgili yazı: [#51 — TimeProvider](https://blog.furkantural.com/Home/Post/51)

Bu yazının iki laboratuvarı var. İkisi de sahte bir saati ileri alıyor ama farklı şeyi sayıyor:

| Laboratuvar | Soru |
|---|---|
| [Lab_51_TimeProviderWaits](../Lab_51_TimeProviderWaits) | Saat 1 saat ileri alınınca 10 dakikalık 10 bekleyişin kaçı bitiyor |
| **Lab_51_TimeProviderWorker** (bu) | 10 dakikada bir çalışan bir işçi, saat 1 saat ileri alınınca kaç tur atıyor |

## İddia

Her senaryo bir `BackgroundService` kuruyor. İşçi her turda saati `FakeTimeProvider`'dan okuyup kaydediyor, sonra
10 dakika bekliyor. Üç bekleme biçimi var:

- `Task.Delay(Aralik, stoppingToken)`: sağlayıcı verilmemiş, gerçek saatle bekleme.
- `Task.Delay(Aralik, zaman, stoppingToken)`: aynı döngü, sağlayıcıyla.
- `PeriodicTimer(Aralik, zaman)` ve `WaitForNextTickAsync`.

İşçi ilk turunu 09:00'da atıp beklemeye geçince saat 1 saat ileri alınıyor: ya tek `Advance(1 saat)` ile ya
10'ar dakikalık 6 `Advance` ile. 6. ve 7. senaryolarda saat, ilk tur henüz bitmemişken ilerletiliyor; ilk tur,
laboratuvarın tuttuğu bir kapıda bekliyor ve kapı saat ilerledikten sonra açılıyor. Bu, turun içinde süren bir
veritabanı çağrısının taklidi.

Ölçülen birim "Tur": işçinin attığı tur. 09:00'daki ilk tur dahil doğru cevap 7.

## Kanıt

```text
Senaryo                                                                   Tur  Beklenen      Süre     Bellek  Sonuç
─────────────────────────────────────────────────────────────────────  ──────  ─────────  ───────  ─────────  ─────
1) Task.Delay(Aralik) — 6 × Advance(10 dk)                                  1  = 1         127 ms      40 KB  GEÇTİ
2) Task.Delay(Aralik, zaman) — tek Advance(1 saat)                          2  = 2         103 ms       3 KB  GEÇTİ
3) Task.Delay(Aralik, zaman) — 6 × Advance(10 dk)                           7  = 7         108 ms       4 KB  GEÇTİ
4) PeriodicTimer(Aralik, zaman) — tek Advance(1 saat)                       7  = 7         114 ms      27 KB  GEÇTİ
5) PeriodicTimer(Aralik, zaman) — 6 × Advance(10 dk)                        7  = 7         102 ms      13 KB  GEÇTİ
6) Task.Delay(Aralik, zaman) — ilk tur sürerken 6 × Advance(10 dk)          1  = 1         108 ms       3 KB  GEÇTİ
7) PeriodicTimer(Aralik, zaman) — ilk tur sürerken 6 × Advance(10 dk)       2  = 2         110 ms      13 KB  GEÇTİ
```

Sayının yanında laboratuvar her turun okuduğu saati de denetliyor; tutmazsa senaryo istisnayla düşüyor. Dakikalar
09:00'dan itibaren:

| Senaryo | Turların gördüğü dakikalar |
|---|---|
| 1 | 0 |
| 2 | 0, 60 |
| 3 | 0, 10, 20, 30, 40, 50, 60 |
| 4 | 0, 60, 60, 60, 60, 60, 60 |
| 5 | 0, 10, 20, 30, 40, 50, 60 |
| 6 | 0 |
| 7 | 0, 60 |

## Okuma notları

- **Saati sağlayıcıdan okumak yetmiyor.** 1. senaryodaki işçi saati `FakeTimeProvider`'dan okuyor ama
  `Task.Delay`'e sağlayıcıyı vermiyor; saat 1 saat ilerledi, işçi ilk turdan sonra hiç uyanmadı.
- **Tek büyük adım `Task.Delay` döngüsünde turları yutuyor.** 2. senaryoda tek `Advance(1 saat)` bekleyen tek
  zamanlayıcıyı ateşledi; işçi bir tur attı, saati 10:00 gördü ve sonraki beklemeyi 10:10'a kurdu. 09:10–09:50
  arasındaki 5 tur hiç atılmadı. Aynı saat 10'ar dakikalık 6 adımda ilerletilince (3) 7 tur, doğru dakikalarda atıldı.
- **`PeriodicTimer` tek adımda turları atıyor ama saatleri değil.** 4. senaryoda periyodik zamanlayıcı tek
  `Advance` içinde 6 kez ateşlendi ve işçi 7 tur attı; ama son 6 tur saati 10:00 olarak gördü. `FakeTimeProvider`
  saati önce hedefe taşıyor, zamanlayıcıları sonra çağırıyor. Tur gövdesi "15 dakikadan eski kayıtlar" gibi bir
  hesap yapsaydı altı tur da aynı sonucu bulurdu.
- **Tur sürerken ilerleyen saat kayboluyor.** 6. senaryoda saat ilerletilirken işçinin kurulu bir beklemesi yoktu;
  `Task.Delay` tur bittikten sonra, 10:00'dan itibaren kuruldu ve 1 tur kaldı. 7. senaryoda `PeriodicTimer` en
  başta kurulduğu için 6 kez ateşlendi, ama o sırada bekleyen olmadığından altısı tek bir bekleyen tike indi; tur
  bitince işçi bir tur daha attı, toplam 2.
- **3. ve 5. senaryoların 7 vermesi tur gövdesinin eş zamanlı olmasına bağlı.** `Advance` zamanlayıcıyı çağıranın
  iş parçacığında ateşliyor ve `await`'in devamı da orada çalışıyor; tur gövdesinde gerçekten askıda kalan bir
  `await` yoksa işçi bir sonraki beklemesini `Advance` dönmeden kuruyor. Gövdede gerçek bir G/Ç olsaydı adımlar
  arasında işçinin beklemeye geçmesini beklemek gerekirdi; 6. ve 7. senaryolar beklenmediğinde ne olduğunu gösteriyor.

## Çalıştır

```powershell
dotnet run --project Labs/Lab_51_TimeProviderWorker
```

Veritabanı gerekmez.

## Neden bu sayılar sabit

Laboratuvar işçiyi `StartAsync` ile değil, `ExecuteAsync`'i doğrudan çağırarak çalıştırıyor. .NET 10'da
`BackgroundService.StartAsync`, `ExecuteAsync`'i `Task.Run` ile iş parçacığı havuzuna veriyor ve hemen dönüyor;
testin saati işçi beklemeye geçmeden önce mi sonra mı ilerlettiği o durumda bir yarışa kalıyor. Laboratuvarın ilk
hâli `StartAsync` ile başlatıyor ve işçinin "beklemeye geçtim" sinyalini bekliyordu; sinyal `await`'ten hemen önce
verildiği için 4. senaryo bir koşuda 7 yerine 2 tur verdi. `ExecuteAsync` doğrudan çağrılınca ilk tur ve ilk
bekleme çağıranın iş parçacığında kuruluyor; çağrı döndüğünde işçi kesin olarak bekliyor.

`FakeTimeProvider.Advance` zamanlayıcıları sırayla ve çağıranın iş parçacığında ateşliyor. Gerçek saate bağlı
bekleme 10 dakika, laboratuvarın beklediği gerçek süre 100 ms. Laboratuvar 20 kez çalıştırıldı ve 20'sinde de aynı
yedi sayıyı verdi.
