# Lab_58 — Değişmez Girdi: Üst Üste Binen 10 Denemenin Kaçı Sayıldı

İlgili yazı: [#58 — ConcurrentDictionary](https://blog.furkantural.com/Home/Post/58)

Bu yazının iki laboratuvarı var. İkisi de başarısız girişleri kullanıcı başına `ConcurrentDictionary`'de sayan bir
sayacın, iki iş parçacığı belirli bir sırayla buluştuğunda denemeyi kaybedip kaybetmediğine bakıyor ama girdiyi
farklı tasarlıyor:

| Laboratuvar | Soru |
|---|---|
| [Lab_58_LockedEntries](../Lab_58_LockedEntries) | Girdi kilitlenen bir kuyrukken süpürmeye denk gelen 10 denemenin kaçı sayılıyor, hangi düzeltme hangi pencereyi kapatıyor |
| **Lab_58_ImmutableEntries** (bu) | Girdi değişmez bir diziyken üst üste binen 10 denemenin kaçı sayılıyor |

## İddia

Sayaç aynı işi bu kez kilitsiz yapıyor. Girdi, deneme anlarını tutan değişmez bir dizi (`Denemeler`, içinde bir
`ImmutableArray<DateTime>`); her deneme yeni bir dizi üretip sözlüğe yazıyor. Süpürme, 15 dakikalık pencerede
denemesi kalmayan diziyi siliyor; başarılı giriş anahtarı koşulsuz siliyor.

Yazmanın iki yolu:

- **`TryGetValue` + indeksleyici:** diziyi oku, yenisini hesapla, `girdiler[anahtar] = yeni` ile yaz.
- **`AddOrUpdate`:** aynı hesap güncelleme fabrikasında. `AddOrUpdate` yeni diziyi yalnızca sözlükteki dizi hâlâ
  okunan diziyse yazar; değilse güncel diziyi okuyup fabrikayı yeniden çağırır, anahtar yoksa ekleme yoluna geçer.

Silmenin iki yolu: koşulsuz (`TryRemove(anahtar, out _)`) ve karşılaştırmalı (`TryRemove(KeyValuePair)`).

`Denemeler`, `Equals`'ı ezmeyen bir sınıf. `AddOrUpdate`'in içindeki karşılaştırma da `TryRemove(KeyValuePair)` da
değeri `EqualityComparer<TValue>.Default` ile karşılaştırdığı için bu, "aynı nesne mi" sorusu demek.

Pencereler:

| Pencere | Sıra |
|---|---|
| İki deneme üst üste | İkinci deneme, birincinin okuması ile yazması arasında baştan sona çalıştı |
| Süpürme, deneme girdiyi okuduktan sonra | Deneme diziyi okudu; yazmadan önce süpürme baştan sona çalıştı |
| Deneme, süpürme karar verdikten sonra | Süpürme diziyi bayat buldu; silmeden önce deneme baştan sona çalıştı |
| Giriş ve deneme, süpürme karar verdikten sonra | Süpürme diziyi bayat buldu; silmeden önce başarılı bir giriş anahtarı sildi ve yeni bir deneme yeni bir dizi yazdı |

Her senaryo toplam 10 deneme kaydediyor: 10 tekrarda birer ya da 5 tekrarda ikişer. Her tekrarda yeni bir sayaç
kuruluyor; kullanıcının 20 dakika önceki tek denemesi yüzünden dizisi bayat. Ölçülen birim "Sayılan": sayacın sonunda
pencere içinde gördüğü deneme. Hiçbir deneme kaybolmasaydı her senaryoda 10 olurdu.

## Kanıt

```text
Senaryo                                                                                     Sayılan  Beklenen      Süre     Bellek  Sonuç
──────────────────────────────────────────────────────────────────────────────────────────  ───────  ─────────  ───────  ─────────  ─────
1) AddOrUpdate, karşılaştırmalı silme — süpürme denemeden önce ve sonra, üst üste binmeden       10  = 10          4 ms      26 KB  GEÇTİ
2) TryGetValue + indeksleyici — iki deneme üst üste, 5 × 2                                        5  = 5           2 ms      31 KB  GEÇTİ
3) AddOrUpdate — iki deneme üst üste, 5 × 2                                                      10  = 10          0 ms      17 KB  GEÇTİ
4) AddOrUpdate, koşulsuz silme — deneme, süpürme karar verdikten sonra                            0  = 0           2 ms      30 KB  GEÇTİ
5) AddOrUpdate, karşılaştırmalı silme — süpürme, deneme girdiyi okuduktan sonra                  10  = 10          0 ms      29 KB  GEÇTİ
6) AddOrUpdate, karşılaştırmalı silme — deneme, süpürme karar verdikten sonra                    10  = 10          1 ms      31 KB  GEÇTİ
7) AddOrUpdate, karşılaştırmalı silme — giriş ve deneme, süpürme karar verdikten sonra           10  = 10          1 ms      31 KB  GEÇTİ
```

Sıranın gerçekten kurulduğu her tekrarda ayrıca denetleniyor; kurulmadıysa laboratuvar istisnayla düşüyor: ara noktaya
gelinip gelinmediği; üst üste binen iki denemede ikincinin gerçekten araya girdiği ve güncelleme fabrikasının
`AddOrUpdate` ile tam 3 kez, indeksleyiciyle hiç çağrılmadığı; araya giren süpürmenin diziyi gerçekten sildiği;
süpürmenin kararından sonra çalışan denemenin hiç beklemeden bittiği. Kontrol senaryosunda ilk süpürmenin bayat diziyi
sildiği ve ikincisinin yeni diziye dokunmadığı da denetleniyor.

## Okuma notları

- **Kilit yokken iki deneme birbirini ezdi.** İndeksleyici koşulsuz yazıyor; ikinci deneme araya girince sonra yazan
  birinci, ikincinin dizisini kendi hesapladığı diziyle ezdi ve 10 denemenin 5'i sayıldı (2). `AddOrUpdate` aynı
  sırada 10'da 10 saydı (3): birinci denemenin yazması, okuduğu dizi artık sözlükte olmadığı için tutmadı ve fabrika
  güncel diziyle yeniden çağrıldı. Kilitli tasarımda bu yarış yok, çünkü iki deneme aynı girdinin kilidinde sıraya
  giriyor.
- **Fabrika birden fazla çalışıyor.** 3. senaryonun her tekrarında güncelleme fabrikası 3 kez çağrıldı: birinci
  denemede iki, ikincide bir. Fabrikanın içine bir yan etki (log, dış sayaç, bildirim) konursa o yan etki de deneme
  sayısından fazla olur. Fabrika yalnızca yeni değeri hesaplamalı.
- **Birinci pencere kendiliğinden kapandı.** Süpürme diziyi sildikten sonra güncellemenin karşılaştırması anahtarı
  bulamadı ve `AddOrUpdate` ekleme yoluna geçti (5). Kilitli tasarımda bunun için ayrıca yeniden bakma gerekiyordu.
- **Silme yine karşılaştırmalı olmalı.** Koşulsuz silen süpürme, bayat sandığı dizinin yerine yazılmış yeni diziyi
  götürdü (4). Karşılaştırmalı silme ikinci ve üçüncü pencerede tutmadı ve 10'da 10 sayıldı (6, 7). Kilitsiz
  tasarımın güvencesi tek bir kurala dayanıyor: sözlüğe yazan da sözlükten silen de okuduğu değerle karşılaştırarak
  yazıyor ya da siliyor.

## Çalıştır

```powershell
dotnet run --project Labs/Lab_58_ImmutableEntries
```

Veritabanı gerekmez.

## Neden bu sayılar sabit

Pencereler zamanlamaya bırakılmıyor, sırayla kuruluyor. İki deneme üst üste bindiğinde ikinci deneme, birincinin
okuması ile yazması arasındaki ara noktada başka bir iş parçacığında çalıştırılıyor ve birinci onun bitmesini
bekliyor; araya giren süpürme de aynı noktada aynı biçimde çalışıyor. Süpürmenin kararından sonraki pencerelerde
deneme, karar ile silme arasındaki ara noktada ayrı bir iş parçacığında başlatılıyor ve süpürme onun bitmesini
bekliyor. Ara noktalar tek kullanımlık: yeniden deneyen ya da araya giren iş ikinci kez durdurulmuyor. Saat yok;
deneme anları sabit `DateTime` değerleri. Her tekrar yeni bir sayaçla ve tek bir anahtarla başlıyor. .NET 10.0.16
üzerinde laboratuvar 20 kez çalıştırıldı ve 20'sinde de aynı yedi sayıyı verdi.
