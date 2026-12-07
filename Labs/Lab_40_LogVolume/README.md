# Lab_40 — Source-Generated Logging: Log Hacmi

İlgili yazı: [#40 — Source-Generated Logging](https://blog.furkantural.com/Home/Post/40)

Bu yazının üç laboratuvarı var. Her biri ayrı bir proje tarzında kurulu ve ayrı bir birim ölçüyor:

| Laboratuvar | Proje tarzı | Ölçülen |
|---|---|---|
| [Lab_40_LoggerMessageCost](../Lab_40_LoggerMessageCost) | Konsol uygulaması | Çağrı başına ayrılan bayt |
| [Lab_40_TelemetryFields](../Lab_40_TelemetryFields) | Web API + arka plan işçisi | Telemetri sözleşmesine uyan alan |
| **Lab_40_LogVolume** (bu) | Worker servisi | Süreçten çıkan kayıt |

## İddia

Bir worker servisi (`Host.CreateApplicationBuilder` ve bir `BackgroundService`) her işte 10
mutabakat kaydı işliyor. Her kayıt için `[LoggerMessage]` metotlarıyla 3 Debug, iş sonunda 1
Information yazıyor. Hatalı işte 7. kayıt bir Error daha yazıyor ve işçi, tampon kuruluysa,
`GlobalLogBuffer.Flush()` çağırıyor. Değişen şey en düşük seviye, global log tamponu ve log
örneklemesi. Ölçülen, OpenTelemetry dışa aktarıcısına ulaşan **kayıt sayısı**.

Proje `Microsoft.Extensions.Telemetry.Abstractions` paketine doğrudan başvurmuyor; tamponu ve
örnekleyiciyi getiren `Microsoft.Extensions.Telemetry` paketine başvuruyor. O paket Abstractions'ı geçişli
olarak getirdiği için `[LoggerMessage]` metotlarını yerleşik üreteç değil, genişletilmiş üreteç yazıyor
(`obj/` altındaki üretilen dosyanın klasörü `Microsoft.Gen.Logging`).

## Kanıt

```text
Senaryo                                                 Kayıt  Beklenen      Süre     Bellek  Sonuç
─────────────────────────────────────────────────────  ──────  ─────────  ───────  ─────────  ─────
1) Information, sağlıklı iş                                 1  = 1         138 ms     584 KB  GEÇTİ
2) Information, hatalı iş                                   2  = 2           6 ms     465 KB  GEÇTİ
3) Debug, sağlıklı iş                                      31  = 31          1 ms     373 KB  GEÇTİ
4) Debug + global tampon, sağlıklı iş                       1  = 1          19 ms     455 KB  GEÇTİ
5) Debug + global tampon, hatalı iş                        32  = 32          5 ms     460 KB  GEÇTİ
6) Aynısı, AutoFlushDuration = 0                           23  = 23          1 ms     435 KB  GEÇTİ
7) Global tampon, önce sağlıklı sonra hatalı iş            63  = 63          2 ms     454 KB  GEÇTİ
8) Global tampon, önce hatalı sonra sağlıklı iş            63  = 63          1 ms     435 KB  GEÇTİ
9) İz tabanlı örnekleme, 10 hatalı iş, 3'ü örneklendi       6  = 6           3 ms     387 KB  GEÇTİ
10) Aynısı, hatayı koruyan özel örnekleyici                13  = 13          1 ms     386 KB  GEÇTİ
```

Okuma notları:

- **1 ve 2, Information.** Sağlıklı işten 1, hatalı işten 2 kayıt çıktı. Hata görünüyor, ama hatadan
  önceki 21 Debug kaydı hiç yazılmadı; hatayı anlamak için gereken öncesi yok.
- **3, Debug.** Ayrıntı var, ama hiçbir şey ters gitmemişken de her işten 31 kayıt çıkıyor.
- **4 ve 5, global tampon.** Debug kayıtları dışarı yerine bellekteki tampona yazıldı. Sağlıklı işten
  yalnızca 1 kayıt çıktı, hatalı işten 32: hatalı iş Debug seviyesinin bütün ayrıntısını verdi,
  sağlıklı iş Information seviyesi kadar az kayıt bıraktı.
- **5'in içi ve 6.** Error anında `Flush()` tampondaki 21 kaydı döktü. Kalan 9 Debug kaydı tampona hiç
  girmedi: döküm, tamponu `AutoFlushDuration` süresince (varsayılan 30 saniye) kapatır ve o arada
  kayıtlar doğrudan çıkar. 6'da süre sıfır: 21 kayıt, Error ve iş sonu, toplam 23. Hatadan sonraki 9
  kayıt tamponda kaldı.
- **7, tampon işe değil sürece ait.** İkinci işin hatası, birinci ve sağlıklı işin 30 Debug kaydını
  da döktü: 31 + 32 = 63. Çok iş işleyen bir işçide tek bir hata, tamponda bekleyen bütün işlerin
  ayrıntısını döker. ASP.NET Core'daki istek başına tampon (`AddPerIncomingRequestBuffer`) bunu istek
  ölçeğinde sınırlar; worker için hazır bir iş kapsamı yoktur.
- **8, döküm sonrası pencere.** Hatalı işten hemen sonra gelen sağlıklı iş 30 saniyelik pencereye
  düştü ve Debug kayıtlarının hepsi doğrudan çıktı: yine 63.
- **9, iz tabanlı örnekleme.** `AddTraceBasedSampler` kaydı yalnızca `Activity.Current?.Recorded ?? true`
  ile değerlendirir; seviyeye bakmaz. On hatalı işten yalnızca izi örneklenen üçü kayıt bıraktı: 6.
  Örneklenmeyen yedi işin Error kaydı da düştü.
- **10, hatayı koruyan örnekleyici.** `LoggingSampler`'dan türeyen tek metotluk bir sınıf Error ve
  üstünü her zaman geçiriyor, gerisini izin kararına bırakıyor: 3 × 2 + 7 = 13.

## Çalıştır

```powershell
dotnet run
```

Veritabanı ve sunucu gerekmez. Her senaryo kendi host'unu kurar, işleri kuyruğa koyar, işçinin
bitirmesini bekler ve host'u kapatır.

## Neden bu sayılar sabit

İşler tek bir işçide sırayla işlenir. Dışa aktarıcı `SimpleLogRecordExportProcessor` ile eşzamanlı
çalışır ve yalnızca işçinin kategorisini sayar; çerçevenin kayıtları sayılmaz. Örnekleme kararı
rastgele değildir: her iş, örneklenip örneklenmediği bayrakla açıkça belirtilmiş uzak bir ebeveyn
bağlamıyla gelir ve OpenTelemetry'nin varsayılan, ebeveyne dayalı örnekleyicisi bu kararı izler. 8'deki
pencere 30 saniyedir; iki iş arasında milisaniyeler geçer.

Beklentiler koda gömülüdür ve işin yapısından hesaplanır:

- sağlıklı iş: Information'da 1; Debug'da 10 × 3 + 1 = 31
- hatalı iş: Information'da 2; Debug'da 10 × 3 + 2 = 32
- tampon ve sağlıklı iş: tampona giren 30 kayıt dökülmez → 1
- tampon ve hatalı iş: hataya kadar 7 × 3 = 21 kayıt dökülür, kalan 9 kayıt pencere açık olduğu için
  doğrudan çıkar → 21 + 9 + 2 = 32; pencere sıfırsa → 21 + 2 = 23
- 7 ve 8: 31 + 32 = 63
- iz tabanlı örnekleme: örneklenen 3 iş × 2 = 6; hatayı koruyan örnekleyici: 6 + 7 = 13

Kurulum denetimleri: her senaryoda bütün işler işlenmiş olmalı; örnekleme senaryolarında işçinin
başlattığı her `Activity`'nin kaydedilme kararı, işin taşıdığı iz bayrağıyla aynı olmalı.

Süre ve bellek sütunları denetlenmez ve yazıda kullanılmaz. Laboratuvar üst üste beş kez koşturuldu
ve beşinde de aynı sayıları verdi.
