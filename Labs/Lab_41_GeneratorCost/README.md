# Lab_41 — Source-Generated Logging, Part 2: Üreteç Maliyeti

İlgili yazı: [#41 — Source-Generated Logging, Part 2](https://blog.furkantural.com/Home/Post/41) ·
Part 1: [#40](https://blog.furkantural.com/Home/Post/40)

Bu yazının dört laboratuvarı var. Her biri ayrı bir proje tarzında kurulu ve ayrı bir birim ölçüyor:

| Laboratuvar | Proje tarzı | Ölçülen |
|---|---|---|
| **Lab_41_GeneratorCost** (bu) | Konsol uygulaması | Çağrı başına ayrılan bayt |
| [Lab_41_RequestBuffer](../Lab_41_RequestBuffer) | Web API + arka plan işçisi | Dışa aktarıcıya ulaşan kayıt |
| [Lab_41_BatchTracing](../Lab_41_BatchTracing) | Worker servisi | Gönderime bağlı kalan istek izi |
| [Lab_41_LogContractTests](../Lab_41_LogContractTests) | xUnit test projesi | Kırmızıya dönen test koşusu |

## İddia

Projeye `Microsoft.Extensions.Telemetry.Abstractions` eklenince `[LoggerMessage]` metotlarını yerleşik
üreteç değil `Microsoft.Gen.Logging` yazar ([Lab_40_TelemetryFields](../Lab_40_TelemetryFields)).
[Lab_40_LoggerMessageCost](../Lab_40_LoggerMessageCost)'taki sıfırlar yerleşik üretece aitti. Bu
laboratuvar aynı soruyu telemetri paketinin üreteci için soruyor: değer türü, `string` ve
`[LogProperties]` parametreleriyle; düz kaydedici ile `EnableRedaction`'ın kurduğu kaydedici
üzerinden; sınıflandırılmış bir parametre HMAC ile gizlenirken, sağlayıcı değeri okurken ve okumazken.

Sağlayıcı kaydı alır; istenirse alanların değerini bir dışa aktarıcı gibi `Convert.ToString` ile metne
çevirir. Ölçülen, 10.000 çağrının ayırdığı baytın çağrı başına düşen payı.

## Kanıt

Varsayılan sürüm, `Microsoft.Extensions.Telemetry.*` 10.11.1:

```text
Senaryo                                                 Bayt/çağrı  Beklenen      Süre     Bellek  Sonuç
──────────────────────────────────────────────────────  ──────────  ─────────  ───────  ─────────  ─────
1) LoggerMessage.Define, iki int                                 0  = 0          11 ms       2 KB  GEÇTİ
2) [LoggerMessage], iki int, Debug kapalı                        0  = 0           0 ms      104 B  GEÇTİ
3) [LoggerMessage], iki int                                     48  = 48          4 ms     516 KB  GEÇTİ
4) [LoggerMessage], iki string                                   0  = 0           2 ms      168 B  GEÇTİ
5) [LogProperties], int + decimal + int                         80  = 80          4 ms     860 KB  GEÇTİ
6) EnableRedaction'lı kaydedici, iki int                        48  = 48         11 ms     516 KB  GEÇTİ
7) Sınıflandırılmış e-posta, düz kaydedici                     232  = 232         6 ms     2,4 MB  GEÇTİ
8) Sınıflandırılmış e-posta, değer okunmadı                    232  = 232        15 ms     2,4 MB  GEÇTİ
9) Düz e-posta, değer okundu                                     0  = 0           6 ms      168 B  GEÇTİ
10) Sınıflandırılmış e-posta, değer okundu                     312  = 312        30 ms     3,3 MB  GEÇTİ
11) LoggerMessage.Define, EnableRedaction'lı kaydedici          64  = 64          4 ms     688 KB  GEÇTİ
```

Aynı kod, `dotnet run -p:TelemetriSurumu=11.1.0` ile:

```text
Senaryo                                                 Bayt/çağrı  Beklenen      Süre     Bellek  Sonuç
──────────────────────────────────────────────────────  ──────────  ─────────  ───────  ─────────  ─────
1) LoggerMessage.Define, iki int                                 0  = 0          12 ms       3 KB  GEÇTİ
2) [LoggerMessage], iki int, Debug kapalı                        0  = 0           0 ms      104 B  GEÇTİ
3) [LoggerMessage], iki int                                     48  = 48          5 ms     516 KB  GEÇTİ
4) [LoggerMessage], iki string                                   0  = 0           2 ms      168 B  GEÇTİ
5) [LogProperties], int + decimal + int                         80  = 80          4 ms     860 KB  GEÇTİ
6) EnableRedaction'lı kaydedici, iki int                        48  = 48         11 ms     516 KB  GEÇTİ
7) Sınıflandırılmış e-posta, düz kaydedici                       0  = 0           3 ms      256 B  GEÇTİ
8) Sınıflandırılmış e-posta, değer okunmadı                      0  = 0          12 ms       1 KB  GEÇTİ
9) Düz e-posta, değer okundu                                     0  = 0           6 ms      168 B  GEÇTİ
10) Sınıflandırılmış e-posta, değer okundu                      80  = 80         30 ms     860 KB  GEÇTİ
11) LoggerMessage.Define, EnableRedaction'lı kaydedici          64  = 64          6 ms     688 KB  GEÇTİ
```

Okuma notları:

- **1, karşılaştırma noktası.** Telemetri paketi projede olduğu için yerleşik üreteç burada çalışmaz.
  Onun altı argümana kadar yazdığı kalıp `LoggerMessage.Define`'dır; Lab_40'ta ikisi aynı sonucu verdi.
  Argümanlar genel bir yapının içinde, kutulanmadan taşındı: 0.
- **2, seviye kapalı.** Üretilen metot `if (!logger.IsEnabled(...)) return;` ile başlar: 0. Telemetri
  paketine geçmek bu sıfırı bozmaz.
- **3, 4 ve 5, seviye açık.** `Microsoft.Gen.Logging` değerleri `LoggerMessageState`'in
  `KeyValuePair<string, object?>` dizisine yazar. Durum nesnesi iş parçacığına özgüdür ve yeniden
  kullanılır; ayrılan yalnızca kutulardır. İki `int` 48 bayt; iki `string` 0, çünkü referans
  kutulanmaz; `[LogProperties]` ile açılan sipariş (`int`, `decimal`, `int`) 24 + 32 + 24 = 80 bayt.
  Aynı kaydı 1'deki kalıp 0 baytla taşıyor.
- **6, kaydedicinin kendisi.** `EnableRedaction` (ve `AddGlobalBuffer`, `AddSampler`) varsayılan
  kaydedici fabrikasını `ExtendedLogger` üreten bir fabrikayla değiştirir. Bu kaydedici alanları
  sağlayıcıya iş parçacığına özgü bir birleştiriciyle (`ModernTagJoiner`) taşır ve çağrı başına bir şey
  ayırmaz: yine iki kutu, 48. Sağlayıcıya ulaşan durumun türü laboratuvarda ayrıca denetlenir.
- **7 ve 8, sınıflandırılmış parametre.** 10.11 üreteci `[KisiselVeri]` işaretli parametre için her
  çağrıda şu satırı yazar:

  ```csharp
  state.ClassifiedTagArray[0] = new("kullanici.eposta", eposta,
      new global::Microsoft.Extensions.Compliance.Classification.DataClassificationSet(...));
  ```

  Küme her çağrıda bir `HashSet` ile birlikte kurulur: 232 bayt. Redaksiyon kurulu olmasa da (7)
  ödenir; o durumda kayıt e-postasız gider (Lab_40), bedel yine ödenir. Redaksiyon kuruluyken (8)
  kayda belirteç değil, havuzdan alınan bir `JustInTimeRedactor` konur; sağlayıcı değeri okumadığı için
  HMAC hiç hesaplanmaz.
- **9 ve 10, değer okununca.** Sağlayıcı alanı metne çevirince redaktör çalışır. `HmacRedactor` özeti
  yığında (`stackalloc`) hesaplar; kümenin üstüne eklenen yalnızca belirteç metnidir: `41:` ön eki ve 24
  karakterlik base64, 27 karakter, 80 bayt. Bu kısım çağrı noktasında değil, değeri okuyan dışa
  aktarıcıda ödenir. Sınıflandırılmamış bir `string` okunurken kendisi döner: 0.
- **11.1.0.** Üreteç kümeyi sınıfın statik bir alanında bir kez kurar
  ([dotnet/extensions#7874](https://github.com/dotnet/extensions/pull/7874), 11.0.0 ile geldi; 10.11.1
  servis sürümünde yok). 7 ve 8 sıfıra iner, 10'da yalnızca belirteç kalır. 11.x paketleri `net10.0`'ı
  da hedefler; bu laboratuvar her iki sürümde de `net10.0` üzerinde koşar. Diğer sekiz senaryo iki
  sürümde aynıdır.
- **11, `Define` genişletilmiş kaydedicide.** 1'deki kalıp `EnableRedaction`'lı kaydedicide 64 bayt
  ayırdı; aynı kaydedicide üretilen metodun 48'inden fazla. `ExtendedLogger` durumu `LoggerMessageState`
  değilse eski yola (`LegacyPath`) düşer: `Define`'ın `LogValues<int, int>` yapısı birleştiricinin
  `State` alanına yazılırken ve `IReadOnlyList<KeyValuePair<string, object?>>` olarak sınanırken iki
  kez kutulanır, 32'şer bayt. `Define`'ın sıfırı yalnızca düz kaydedicide geçerli.

## Çalıştır

```powershell
dotnet run
dotnet run -p:TelemetriSurumu=11.1.0
```

Veritabanı ve sunucu gerekmez. Debug ve Release yapılandırmalarında aynı sayıları verir.

## Neden bu sayılar sabit

Ölçüm Lab_40 ile aynı yöntemle yapılır: `GC.GetAllocatedBytesForCurrentThread()`, yalnızca çağrıları
yapan iş parçacığında; 1.000 çağrıyla ısınma, 10.000 çağrıyla ölçüm, toplamın 10.000'e bölümü. Tek
seferlik ayırmalar (iş parçacığına özgü durum, havuzun ilk nesnesi) bölmede sıfıra iner.

Beklentiler ölçümden değil 64 bit nesne düzeninden hesaplanır ve koda gömülüdür:

- nesne başlığı ile tür işaretçisi 16 bayt, dizi uzunluk alanı 8, referans 8; her nesne 8'in katına
  yuvarlanır
- kutulanmış `int` = 16 + 8 = 24, kutulanmış `decimal` = 16 + 16 = 32
- `string` = 16 + 4 (uzunluk) + 2 (sonlandırıcı) + 2 × karakter; 27 karakterlik belirteç 76 → 80
- kutulanmış `LogValues<int, int>` = 16 + 8 (biçimlendirici referansı) + 4 + 4 = 32; eski yolda iki kez
  → 64
- `DataClassificationSet`: küme nesnesi 16 + 8 + 4 → 32; içindeki `HashSet` 16 + 3 × 8 + 8 + 4 × 4 = 64;
  ilk eklemede kapasite 3 olur: kova dizisi `int[3]` 16 + 8 + 12 → 40, girdi dizisi 3 × 24
  (`hashCode` + `next` + iki `string` referanslı `DataClassification`) 16 + 8 + 72 = 96; toplam 232
- 11.x paketinde küme statik alandadır: 0. Hangi beklentinin kullanılacağına yüklenen
  `Microsoft.Extensions.Telemetry.Abstractions`'ın ana sürümü karar verir

Kurulumun gerçekten kurulduğu da denetlenir: süreç 64 bit olmalı; Debug kapalı, Information açık
olmalı; seviye kapalı senaryoda sağlayıcıya hiç kayıt ulaşmamalı, açık senaryolarda 10.000 çağrının
10.000'i de ulaşmalı; düz kaydedicide sağlayıcının aldığı durum `LoggerMessageState`, redaksiyonlu
kaydedicide `ModernTagJoiner`, redaksiyonlu kaydedicideki `Define` için `LegacyTagJoiner` olmalı;
değer okunan senaryolarda sağlayıcının okuduğu e-posta alanı ya ham e-postaya ya da laboratuvarın
`HMACSHA256` ile bağımsız hesapladığı belirtece eşit olmalı.

Süre ve bellek sütunları denetlenmez ve yazıda kullanılmaz. Laboratuvar iki sürümle de üst üste beşer
kez koşturuldu ve her seferinde aynı sayıları verdi.
