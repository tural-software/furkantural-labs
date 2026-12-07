# Lab_40 — Source-Generated Logging: Çağrı Maliyeti

İlgili yazı: [#40 — Source-Generated Logging](https://blog.furkantural.com/Home/Post/40)

Bu yazının üç laboratuvarı var. Her biri ayrı bir proje tarzında kurulu ve ayrı bir birim ölçüyor:

| Laboratuvar | Proje tarzı | Ölçülen |
|---|---|---|
| **Lab_40_LoggerMessageCost** (bu) | Konsol uygulaması | Çağrı başına ayrılan bayt |
| [Lab_40_TelemetryFields](../Lab_40_TelemetryFields) | Web API + arka plan işçisi | Telemetri sözleşmesine uyan alan |
| [Lab_40_LogVolume](../Lab_40_LogVolume) | Worker servisi | Süreçten çıkan kayıt |

## İddia

Aynı kayıt (iki `int` argüman) dört yolla yazılıyor: `LogDebug`/`LogInformation` genişletme
metotları, `IsEnabled` ile korunan çağrı, `LoggerMessage.Define` ve `[LoggerMessage]` kaynak
üreteci. Debug kapalı, Information açık. Sağlayıcı kaydı alıp hiçbir şey yapmıyor; ölçülen şey
sağlayıcının değil **çağrı noktasının** maliyeti: 10.000 çağrının ayırdığı baytın çağrı başına düşen
payı.

## Kanıt

```text
Senaryo                                       Bayt/çağrı  Beklenen      Süre     Bellek  Sonuç
────────────────────────────────────────────  ──────────  ─────────  ───────  ─────────  ─────
1) LogDebug, Debug kapalı                             88  = 88          4 ms     948 KB  GEÇTİ
2) if (IsEnabled) LogDebug, Debug kapalı               0  = 0           0 ms       1 KB  GEÇTİ
3) LoggerMessage.Define, Debug kapalı                  0  = 0           0 ms       3 KB  GEÇTİ
4) [LoggerMessage], Debug kapalı                       0  = 0           0 ms      104 B  GEÇTİ
5) LogInformation, kayıt sağlayıcıya ulaştı           88  = 88          1 ms     945 KB  GEÇTİ
6) [LoggerMessage], kayıt sağlayıcıya ulaştı           0  = 0           1 ms      192 B  GEÇTİ
7) LogInformation, yedi argüman                      248  = 248         2 ms     2,6 MB  GEÇTİ
8) [LoggerMessage], yedi argüman                       0  = 0           1 ms      192 B  GEÇTİ
```

Okuma notları:

- **1, seviye kapalıyken ödenen bedel.** `LogDebug(string, params object?[])` çağrılmadan önce iki
  elemanlı bir `object[]` kurulur ve iki `int` kutulanır. Kayıt hiçbir sağlayıcıya ulaşmadı;
  laboratuvar bunu sağlayıcıdaki sayaçla ayrıca doğruluyor. Bedel yine de çağrı başına 88 bayt:
  dizi 40, kutular 24'er.
- **2, elle koruma.** `if (logger.IsEnabled(LogLevel.Debug))` dizi ile kutuları koşulun içine aldı ve
  sonuç 0 oldu. Doğru bir çözüm, ama her çağrı noktasına elle yazılıyor ve seviye iki yerde tekrar
  ediliyor.
- **3, eski çözüm.** `LoggerMessage.Define<int, int>` döndürdüğü temsilcide önce `IsEnabled`'a bakar
  ve argümanları kendi türleriyle taşır: 0. Her kayıt için ayrı bir statik alan ve şablon gerekir; en
  fazla altı argüman alır.
- **4, kaynak üreteci.** `[LoggerMessage]` ile işaretlenen `partial` metodun gövdesini derleme
  sırasında üreteç yazar. Üretilen kod `IsEnabled` denetimiyle başlar ve 3'teki `Define` kalıbını
  `SkipEnabledCheck = true` ile kullanır: 0. Üretilen dosyayı görmek için
  `dotnet build -p:EmitCompilerGeneratedFiles=true` yeterli; dosya `obj/` altına yazılır.
- **5 ve 6, seviye açıkken.** Kayıt sağlayıcıya ulaştı. Klasik çağrı yine 88 bayt ayırdı, çünkü dizi
  ve kutular sağlayıcıdan önce oluşur. Üretilen metot argümanları genel bir yapının içinde kutulamadan
  taşıdı: 0. Gerçek bir sağlayıcı kaydı biçimlendirirken ya da alanlarını okurken ayrıca ayırma yapar;
  o maliyet iki yolda da vardır ve bu laboratuvarın konusu değildir.
- **7 ve 8, altıdan fazla argüman.** Yedi argümanla klasik çağrı 248 bayt ayırdı: dizi 80, kutular
  168. `Define` yedi argüman almaz; üreteç bu metot için kendi `readonly struct`'ını yazdı ve sonuç
  yine 0 oldu.

## Çalıştır

```powershell
dotnet run
```

Veritabanı ve sunucu gerekmez. Debug ve Release yapılandırmalarında aynı sayıları verir.

## Neden bu sayılar sabit

Ölçüm `GC.GetAllocatedBytesForCurrentThread()` ile, yalnızca çağrıları yapan iş parçacığında ve
eşzamanlı bir döngüde yapılır; başka iş parçacıklarının ayırmaları sayılmaz. Her senaryo önce 1.000
çağrıyla ısınır, sonra 10.000 çağrı ölçülür ve toplam 10.000'e tam bölünür. Tek seferlik birkaç yüz
baytlık bir ayırma bölmede sıfıra iner; her çağrıda tekrarlanan bir ayırma inmez.

Beklentiler ölçümden değil 64 bit nesne düzeninden hesaplanır ve koda gömülüdür:

- nesne başlığı ile tür işaretçisi 16 bayt; dizi bunlara 8 baytlık uzunluk alanı ekler; her referans
  8 bayt
- `object[2]` = 16 + 8 + 2 × 8 = 40, `object[7]` = 16 + 8 + 7 × 8 = 80
- kutulanmış `int` = 16 + 4, 8'in katına yuvarlanır → 24
- iki argüman: 40 + 2 × 24 = 88; yedi argüman: 80 + 7 × 24 = 248
- `IsEnabled` denetiminin arkasında kalan ya da argümanları genel bir yapıda taşıyan yollar çağrı
  noktasında hiç ayırmaz → 0

Laboratuvar 64 bit olmayan bir süreçte fırlatır. Kurulumun gerçekten kurulduğu da denetlenir: Debug
kapalı, Information açık olmalı; seviye kapalı senaryolarda sağlayıcıya hiç kayıt ulaşmamalı, açık
senaryolarda 10.000 çağrının 10.000'i de ulaşmalı.

Süre ve bellek sütunları denetlenmez ve yazıda kullanılmaz; bellek sütunu ısınma çağrılarını da
içerir. Laboratuvar üst üste beş kez koşturuldu ve beşinde de aynı sayıları verdi.
