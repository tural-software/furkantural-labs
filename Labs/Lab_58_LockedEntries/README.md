# Lab_58 — Kilitli Girdi: Süpürmeye Denk Gelen 10 Denemenin Kaçı Sayıldı

İlgili yazı: [#58 — ConcurrentDictionary](https://blog.furkantural.com/Home/Post/58)

Bu yazının iki laboratuvarı var. İkisi de başarısız girişleri kullanıcı başına `ConcurrentDictionary`'de sayan bir
sayacın, iki iş parçacığı belirli bir sırayla buluştuğunda denemeyi kaybedip kaybetmediğine bakıyor ama girdiyi
farklı tasarlıyor:

| Laboratuvar | Soru |
|---|---|
| **Lab_58_LockedEntries** (bu) | Girdi kilitlenen bir kuyrukken süpürmeye denk gelen 10 denemenin kaçı sayılıyor, hangi düzeltme hangi pencereyi kapatıyor |
| [Lab_58_ImmutableEntries](../Lab_58_ImmutableEntries) | Girdi değişmez bir diziyken üst üste binen 10 denemenin kaçı sayılıyor |

## İddia

Sayaç her kullanıcı için bir `Girdi` tutuyor: deneme anlarının kuyruğu. Deneme kaydı girdiyi `GetOrAdd` ile alıyor,
`lock (girdi)` içinde 15 dakikadan eski anları atıp yeni anı ekliyor. Süpürme sözlüğü dolaşıyor, her girdiyi
kilitleyip eski anları atıyor ve kuyrukta an kalmadıysa girdiyi siliyor. Her denemede yeni bir kullanıcı adı
üreten bir saldırı sözlüğü sınırsız büyütmesin diye bu süpürme gerekli. Başarılı giriş ise girdiyi kilit
beklemeden siliyor.

`ConcurrentDictionary`'nin her çağrısı tek başına atomik: `GetOrAdd`, `TryGetValue`, `TryRemove`. Ama "girdiyi al,
kilitle, yaz" ile "kilitle, bayat mı bak, sil" ikişer adım ve aralarında başka bir iş parçacığı çalışabiliyor.
Laboratuvar bu araları üç pencere olarak tanımlıyor ve her birine bir iş parçacığını zorla sokuyor:

| Pencere | Sıra |
|---|---|
| Süpürme, deneme girdiyi aldıktan sonra | Deneme `GetOrAdd` ile girdiyi aldı; kilitlemeden önce süpürme baştan sona çalıştı |
| Deneme, süpürme karar verdikten sonra | Süpürme girdiyi bayat buldu; silmeden önce deneme bitene ya da kilitte beklemeye başlayana kadar çalıştı |
| Giriş ve deneme, süpürme karar verdikten sonra | Süpürme girdiyi bayat buldu; silmeden önce başarılı bir giriş girdiyi sildi ve yeni bir deneme yeni bir girdiye yazıldı |

Bunlara süpürmesiz bir sıra ekleniyor: **iki deneme üst üste**, yani ikinci deneme birincinin `GetOrAdd` ile kilit
arasındaki ara noktada baştan sona çalışıyor. Değişmez girdi laboratuvarında aynı sıra iki denemeden birini
kaybettiriyor; burada karşılaştırma için.

Sayacın altı hâli:

| Hâl | Yeniden bakma | Kilit altında silme | Karşılaştırmalı silme |
|---|---|---|---|
| İlk hâl | — | — | — |
| Yeniden bakma | ✓ | — | — |
| Kilit altında silme | — | ✓ | — |
| Kilit altında silme + yeniden bakma | ✓ | ✓ | — |
| Yeniden bakma + karşılaştırmalı silme | ✓ | — | ✓ |
| Üçü birden | ✓ | ✓ | ✓ |

- **Yeniden bakma:** deneme girdiyi kilitledikten sonra sözlükte hâlâ aynı girdinin durduğunu `TryGetValue` ve
  `ReferenceEquals` ile doğruluyor; durmuyorsa baştan deniyor.
- **Kilit altında silme:** süpürme bayat kararını ve silmeyi aynı `lock (girdi)` içinde veriyor.
- **Karşılaştırmalı silme:** `TryRemove(anahtar, out _)` yerine `TryRemove(KeyValuePair)`; sözlükte o anahtarın
  değeri süpürmenin baktığı girdi değilse silmiyor.

Her senaryo toplam 10 deneme kaydediyor: 10 tekrarda birer ya da, iki deneme üst üste bindiğinde, 5 tekrarda ikişer.
Her tekrarda yeni bir sayaç kuruluyor; kullanıcının 20 dakika önceki tek denemesi yüzünden girdisi bayat. Ölçülen birim
"Sayılan": sayacın sonunda pencere içinde gördüğü deneme. Hiçbir deneme kaybolmasaydı her senaryoda 10 olurdu.

## Kanıt

```text
Senaryo                                                                                  Sayılan  Beklenen      Süre     Bellek  Sonuç
───────────────────────────────────────────────────────────────────────────────────────  ───────  ─────────  ───────  ─────────  ─────
1) İlk hâl — süpürme denemeden önce ve sonra, üst üste binmeden                               10  = 10          3 ms      19 KB  GEÇTİ
2) İlk hâl — süpürme, deneme girdiyi aldıktan sonra                                            0  = 0           2 ms      37 KB  GEÇTİ
3) İlk hâl — deneme, süpürme karar verdikten sonra                                             0  = 0           2 ms      22 KB  GEÇTİ
4) İlk hâl — giriş ve deneme, süpürme karar verdikten sonra                                    0  = 0           2 ms      27 KB  GEÇTİ
5) Yeniden bakma — süpürme, deneme girdiyi aldıktan sonra                                     10  = 10          0 ms      21 KB  GEÇTİ
6) Yeniden bakma — deneme, süpürme karar verdikten sonra                                       0  = 0           1 ms      22 KB  GEÇTİ
7) Kilit altında silme — deneme, süpürme karar verdikten sonra                                 0  = 0           1 ms      22 KB  GEÇTİ
8) Kilit altında silme + yeniden bakma — deneme, süpürme karar verdikten sonra                10  = 10          1 ms      24 KB  GEÇTİ
9) Kilit altında silme + yeniden bakma — giriş ve deneme, süpürme karar verdikten sonra        0  = 0           1 ms      26 KB  GEÇTİ
10) Üçü birden — süpürme, deneme girdiyi aldıktan sonra                                       10  = 10          0 ms      21 KB  GEÇTİ
11) Üçü birden — deneme, süpürme karar verdikten sonra                                        10  = 10          1 ms      24 KB  GEÇTİ
12) Üçü birden — giriş ve deneme, süpürme karar verdikten sonra                               10  = 10          1 ms      26 KB  GEÇTİ
13) Yeniden bakma + karşılaştırmalı silme — deneme, süpürme karar verdikten sonra              0  = 0           1 ms      22 KB  GEÇTİ
14) İlk hâl — iki deneme üst üste, 5 × 2                                                      10  = 10          0 ms       9 KB  GEÇTİ
```

**13. ve 14. senaryo yazının denetimi sırasında eklendi.** Editör iki soruyu açık buldu: değişmez girdide
karşılaştırmalı silme ikinci pencereyi tek başına kapatırken kilitli girdide de yetmez mi (13), ve değişmez girdide
iki denemeden birini kaybettiren sıra kilitli girdide ne yapar (14). İkisinin beklentisi de çalıştırmadan önce
gerekçeden yazıldı.

Sıranın gerçekten kurulduğu her tekrarda ayrıca denetleniyor; kurulmadıysa laboratuvar istisnayla düşüyor: ara noktaya
gelinip gelinmediği; üst üste binen iki denemede ikincinin gerçekten araya girdiği; birinci pencerede araya giren
süpürmenin girdiyi gerçekten sildiği; ikinci pencerede denemenin,
silme kilit dışındayken bitmiş, kilit altındayken kilitte bekliyor olduğu; üçüncü pencerede yeni girdiye yazan
denemenin hiç beklemediği. Kontrol senaryosunda ilk süpürmenin bayat girdiyi sildiği ve ikincisinin yeni girdiye
dokunmadığı da denetleniyor.

## Okuma notları

- **Sözlük tutarlı kaldı, deneme kayboldu.** İlk hâl üç pencerenin üçünde de 10 denemenin 0'ını saydı (2, 3, 4).
  Hiçbir senaryoda istisna yok, sözlük bozulmadı; her çağrı kendi işini doğru yaptı. Kaybolan, iki çağrının arasına
  düşen yazma. Aynı sayaç süpürmeyle üst üste binmediğinde 10'da 10 saydı (1).
- **Yeniden bakma birinci pencereyi kapattı, ikinciyi kapatmadı.** Kilidi aldıktan sonra sözlüğe yeniden bakan
  deneme, süpürmenin girdiyi sildiğini gördü ve yeni bir girdiyle yeniden denedi (5). İkinci pencerede ise deneme
  yazarken girdi hâlâ sözlükteydi; bakma geçti, silme ondan sonra geldi (6).
- **Silmeyi kilidin altına almak tek başına yetmedi.** Deneme bu kez kilitte bekledi, ama girdiyi kilitten önce
  almıştı; kilit açıldığında sözlükten çıkmış girdiye yazdı (7). İkinci pencereyi kapatan, iki düzeltmenin birlikte
  olması: silme kilitte, deneme kilidi alınca yeniden bakıyor (8).
- **Üçüncü pencere kilitle kapanmıyor.** Başarılı giriş girdiyi kilit beklemeden siliyor; yeni deneme yeni bir
  girdiye, dolayısıyla başka bir kilide yazıyor. Süpürme eski girdinin kilidini tutarken anahtarla sildiğinde
  sözlükte o an duran yeni girdiyi götürdü (9). `TryRemove(KeyValuePair)` yalnızca süpürmenin baktığı girdiyi
  siliyor; üç düzeltme birlikteyken üç pencerenin üçünde de 10'da 10 sayıldı (10, 11, 12).
- **Karşılaştırmalı silme kilidin yerini tutmuyor.** Değişmez girdide ikinci pencereyi tek başına kapatan
  `TryRemove(KeyValuePair)`, kilitli girdide yeniden bakmayla birlikte bile 10'da 0 saydı (13). Deneme girdinin
  kuyruğunu değiştiriyor ama sözlükteki nesne aynı kalıyor; süpürmenin elindeki çift hâlâ eşit ve silme, yazılmış
  denemeyle birlikte girdiyi götürüyor. Değişebilir girdide karşılaştırmanın göremediği bu yazmayı kilit altında
  silme ile yeniden bakma birlikte yakalıyor (8).
- **Kilit, üst üste binen iki denemeyi sıraya soktu.** İkinci deneme birincinin `GetOrAdd` ile kilit arasında
  baştan sona çalıştığında ikisi de aynı girdiyi aldı ve aynı kilitte sırayla yazdı; ilk hâl 10'da 10 saydı (14).
  Değişmez girdi laboratuvarında indeksleyiciyle yazan iki deneme aynı sırada 10'da 5'te kaldı.

## Çalıştır

```powershell
dotnet run --project Labs/Lab_58_LockedEntries
```

Veritabanı gerekmez.

## Neden bu sayılar sabit

Pencereler zamanlamaya bırakılmıyor, sırayla kuruluyor. Birinci pencerede süpürme, denemenin `GetOrAdd` ile kilit
arasındaki ara noktada başka bir iş parçacığında çalıştırılıyor ve deneme onun bitmesini bekliyor. İkinci ve üçüncü
pencerede deneme, süpürmenin kararı ile silmesi arasındaki ara noktada ayrı bir iş parçacığında başlatılıyor; süpürme,
deneme girdiyi aldıktan sonra ya bitene ya da `ThreadState.WaitSleepJoin` durumuna, yani kilitte beklemeye geçene
kadar duruyor. Kilit dışında silen hâllerde deneme her zaman bitiyor, kilit altında silen hâllerde her zaman
bekliyor; laboratuvar bunu her tekrarda denetliyor. İki deneme üst üste bindiğinde ikinci deneme, birincinin
`GetOrAdd` ile kilit arasındaki ara noktada başka bir iş parçacığında çalıştırılıyor ve birinci onun bitmesini
bekliyor. Ara noktalar tek kullanımlık: yeniden deneyen ya da araya giren iş ikinci kez durdurulmuyor. Saat yok;
deneme anları sabit `DateTime` değerleri. Her tekrar yeni bir sayaçla ve tek bir anahtarla başlıyor. .NET 10.0.16
üzerinde laboratuvar 20 kez çalıştırıldı ve 20'sinde de aynı on dört sayıyı verdi.
