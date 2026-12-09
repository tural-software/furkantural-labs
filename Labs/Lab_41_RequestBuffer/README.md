# Lab_41 — Source-Generated Logging, Part 2: İstek Tamponu

İlgili yazı: [#41 — Source-Generated Logging, Part 2](https://blog.furkantural.com/Home/Post/41) ·
Part 1: [#40](https://blog.furkantural.com/Home/Post/40)

Bu yazının dört laboratuvarı var. Her biri ayrı bir proje tarzında kurulu ve ayrı bir birim ölçüyor:

| Laboratuvar | Proje tarzı | Ölçülen |
|---|---|---|
| [Lab_41_GeneratorCost](../Lab_41_GeneratorCost) | Konsol uygulaması | Çağrı başına ayrılan bayt |
| **Lab_41_RequestBuffer** (bu) | Web API + arka plan işçisi | Dışa aktarıcıya ulaşan kayıt |
| [Lab_41_BatchTracing](../Lab_41_BatchTracing) | Worker servisi | Gönderime bağlı kalan istek izi |
| [Lab_41_LogContractTests](../Lab_41_LogContractTests) | xUnit test projesi | Kırmızıya dönen test koşusu |

## İddia

[Lab_40_LogVolume](../Lab_40_LogVolume) global tamponun sürece ait olduğunu gösterdi ve
`AddPerIncomingRequestBuffer`'ı ölçmeden bıraktı. Bu laboratuvar onu bir web API'sinde ölçüyor.

İki istek aynı anda işleniyor: sağlıklı **A** ve hatalı **B**. İkisi de `Stok ayrılıyor` adlı bir alt
etkinliğin içinde 10 Debug kaydı yazıyor. A bir Information ile bitiyor. B 50 ms bekleyip bir Error
yazıyor ve kayıtlı tamponun `Flush()` metodunu çağırıyor: varsa `PerRequestLogBuffer`, yoksa
`GlobalLogBuffer`. İsteklerden önce, hiçbir isteğe ait olmayan bir `BackgroundService` 5 Debug kaydı
yazmış. Kayıtlar OpenTelemetry'nin log hattından bellekteki bir dışa aktarıcıya gidiyor.

Dört koşu var: tampon yok; global tampon ve A tek başına; global tampon ve A ile B; istek tamponu ve
A ile B. Ölçülen, dışa aktarıcıya ulaşan kayıt sayısı.

## Kanıt

```text
Senaryo                                                                      Kayıt  Beklenen      Süre     Bellek  Sonuç
──────────────────────────────────────────────────────────────────────────  ──────  ─────────  ───────  ─────────  ─────
1) Global tampon, A tek başına: A'dan çıkan                                      1  = 1         333 ms     1,6 MB  GEÇTİ
2) Global tampon, A + hatalı B: A'dan çıkan                                     11  = 11        101 ms     1,2 MB  GEÇTİ
3) Global tampon: A'nın Debug kayıtlarından B'nin izini taşıyan                 10  = 10          0 ms      232 B  GEÇTİ
4) İstek tamponu, A + hatalı B: A'dan çıkan                                      1  = 1          81 ms     987 KB  GEÇTİ
5) İstek tamponu: B'den çıkan                                                   11  = 11          0 ms      208 B  GEÇTİ
6) İstek tamponu: istek dışındaki işçiden çıkan                                  5  = 5           0 ms      136 B  GEÇTİ
7) İstek tamponu: işçinin kayıtlarından B'nin izini taşıyan                      5  = 5           0 ms      160 B  GEÇTİ
8) Tampon yok: B'nin Debug kayıtlarından yazıldığı span'ı taşıyan               10  = 10         75 ms     878 KB  GEÇTİ
9) İstek tamponu: B'nin Debug kayıtlarından yazıldığı span'ı taşıyan             0  = 0           0 ms      160 B  GEÇTİ
10) İstek tamponu: B'nin Debug kayıtlarından döküm anının span'ını taşıyan      10  = 10          0 ms      232 B  GEÇTİ
11) Tampon yok: B'nin Debug kayıtlarından Error'dan önce zamanlanan             10  = 10          0 ms      232 B  GEÇTİ
12) İstek tamponu: B'nin Debug kayıtlarından Error'dan önce zamanlanan           0  = 0           0 ms      160 B  GEÇTİ
```

Okuma notları:

- **1–3, global tampon.** A tek başınayken tampon işini yaptı: dışarı yalnızca Information çıktı. B
  hata verince durum değişti. Global tampon kayıtları kategori başına kuyruklarda tutuyor, ama
  `GlobalLogBuffer.Flush()` bütün kuyrukları döküyor; kategoriyi ayırmak da istekleri yalıtmaz (6'daki
  işçi başka bir kategoride). B'nin `Flush()` çağrısı A'nın 10 Debug kaydını da döktü: 11. Dahası, A'nın
  kayıtları **B'nin iz kimliğiyle** çıktı (3). Hata incelenirken A'nın ayrıntısı B'nin izinde görünür.
- **Neden B'nin izi.** [Log buffering belgesi](https://learn.microsoft.com/en-us/dotnet/core/extensions/logging/log-buffering)
  dökülen kayıtta `ActivityTraceId` ile `ActivitySpanId`'nin "her zaman boş" olduğunu söylüyor; bu,
  kayıtları `IBufferedLogger` üzerinden alan sağlayıcılar için. OpenTelemetry'nin `ILogger` sağlayıcısı
  `IBufferedLogger` değil. Belgenin dediği gibi tampon bu durumda her kaydı sağlayıcıya sıradan bir
  `Log(...)` çağrısıyla geri yazıyor (`BufferedLoggerProxy`). `OpenTelemetryLogger.Log` iz bağlamını
  `Activity.Current`'tan, zamanı `DateTime.UtcNow`'dan alıyor; ikisi de dökümün yapıldığı ana, yani B'nin
  isteğine ait. Alan boş kalmıyor, yanlış doluyor.
- **4 ve 5, istek tamponu.** Her istek kendi tamponunu tutuyor (`IncomingRequestLogBufferHolder`,
  isteğin DI kapsamında). B'nin dökümü A'nın tamponuna dokunmadı; A dökülmeden bitti ve tamponu istekle
  birlikte atıldı: 1. B'den 10 Debug ve Error çıktı: 11.
- **6 ve 7, istek dışındaki kayıtlar.** `AddPerIncomingRequestBuffer` aynı kurallarla bir global tampon
  da kuruyor; `HttpContext`'i olmayan kayıt oraya giriyor. `PerRequestLogBuffer.Flush()` önce isteğin
  tamponunu, sonra global tamponu döküyor; belge de bunu yazıyor ("Flushing the per-request buffer also
  flushes the global buffer"). Belgenin söylemediği, sonucun izi: işçinin 5 kaydı B'nin dökümüyle ve
  B'nin iziyle çıktı.
- **8–10, span.** Tamponsuz koşuda kayıtlar yazıldıkları anda, alt etkinliğin içinde sağlayıcıya ulaştı.
  İstek tamponunda döküm alt etkinlik kapandıktan sonra, isteğin kendi etkinliğinde yapıldı; kayıtlar
  onun span'ını taşıdı. İz doğru, span yanlış.
- **11 ve 12, zaman damgası.** Tampon kaydın özgün zamanını saklıyor, ama yukarıdaki geri yazma yolu
  onu sağlayıcıya iletmiyor. OpenTelemetry zamanı dökümün yapıldığı andan aldı; B'nin 10 Debug kaydının
  hiçbiri Error'dan önce görünmüyor. Belgedeki "original timestamps are preserved" cümlesi
  `IBufferedLogger` uygulayan sağlayıcılar için geçerli; OpenTelemetry 1.21 için değil.

## Çalıştır

```powershell
dotnet run
```

Veritabanı gerekmez. Uygulama her koşuda `127.0.0.1` üzerinde boş bir porta bağlanır ve koşu bitince
kapanır.

## Neden bu sayılar sabit

Eşzamanlılık şansa bırakılmaz; sıra `TaskCompletionSource` kapılarıyla kurulur. İşçi kayıtlarını
isteklerden önce yazar ve laboratuvar bunun bitmesini bekler. B, A Debug kayıtlarını yazmadan başlamaz;
A, B tamponu dökmeden Information yazmaz. B'nin Error'ı Debug kayıtlarından 50 ms sonra yazılır.

Her kurulum ayrı bir uygulama örneğinde koşar; önceki koşunun tamponda kalan kayıtları ya da dökümden
sonra 30 saniye süren `AutoFlushDuration` penceresi sonraki koşuya taşınmaz. Her istek rastgele bir iz
kimliğiyle `traceparent` başlığı taşır. Uç nokta gördüğü iz kimliğini, isteğin span'ını ve alt
etkinliğin span'ını yanıt başlıklarıyla geri bildirir. Laboratuvar iz kimliğinin görüldüğünü, iki
span'ın dolu ve farklı olduğunu, B'nin Error kaydının dışa aktarıcıya ulaştığını denetler; biri
tutmazsa senaryo kurulmamış sayılır. Dışa aktarıcı yalnızca `Lab_41.` kategorilerini sayar;
`Microsoft` kategorileri Warning'e süzülür.

Süre ve bellek sütunları denetlenmez ve yazıda kullanılmaz. Laboratuvar üst üste beş kez koşturuldu ve
beşinde de aynı sayıları verdi.
