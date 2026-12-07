# Lab_40 — Source-Generated Logging: Telemetri Alanları

İlgili yazı: [#40 — Source-Generated Logging](https://blog.furkantural.com/Home/Post/40)

Bu yazının üç laboratuvarı var. Her biri ayrı bir proje tarzında kurulu ve ayrı bir birim ölçüyor:

| Laboratuvar | Proje tarzı | Ölçülen |
|---|---|---|
| [Lab_40_LoggerMessageCost](../Lab_40_LoggerMessageCost) | Konsol uygulaması | Çağrı başına ayrılan bayt |
| **Lab_40_TelemetryFields** (bu) | Web API + arka plan işçisi | Telemetri sözleşmesine uyan alan |
| [Lab_40_LogVolume](../Lab_40_LogVolume) | Worker servisi | Süreçten çıkan kayıt |

## İddia

Bir web API'si aynı siparişi farklı yollarla kaydediyor; kayıtlar OpenTelemetry'nin log hattından
geçip bellekteki bir dışa aktarıcıya gidiyor. Panonun, alarmın ve sorgunun dayandığı altı alanlık bir
**telemetri sözleşmesi** var:

| Alan | Beklenen değer |
|---|---|
| olay adı (`EventId.Name`) | istekte `SiparisAlindi`, işçide `SiparisIslendi` |
| iz kimliği (`TraceId`) | isteğin `traceparent` başlığındaki iz kimliği |
| `siparis.Id` | `1001` |
| `siparis.Tutar` | `249.90` |
| `siparis.Adet` | `3` |
| `kullanici.eposta` | e-postanın HMAC belirteci, e-postanın kendisi değil |

Ölçülen, bu altı alandan kaçının beklenen değerle ulaştığı.

## Kanıt

```text
Senaryo                                              Sözleşme alanı  Beklenen      Süre     Bellek  Sonuç
───────────────────────────────────────────────────  ──────────────  ─────────  ───────  ─────────  ─────
1) Klasik, nesne tek yer tutucuda                                 1  = 1          86 ms     394 KB  GEÇTİ
2) Klasik, Serilog alışkanlığıyla {@Siparis}                      1  = 1           1 ms       8 KB  GEÇTİ
3) Klasik, alanlar tek tek ve EventId elle                        5  = 5           0 ms       7 KB  GEÇTİ
4) [LoggerMessage], EnableRedaction yok                           5  = 5           7 ms     205 KB  GEÇTİ
5) [LoggerMessage], EnableRedaction + HMAC                        6  = 6           4 ms       8 KB  GEÇTİ
6) Kuyruk + BackgroundService, iz bağlamı taşınmadı               5  = 5           1 ms       7 KB  GEÇTİ
7) Kuyruk + BackgroundService, iz bağlamı taşındı                 6  = 6           0 ms       7 KB  GEÇTİ
```

Okuma notları:

- **1, nesneyi tek yer tutucuya vermek.** `{Siparis}` nesneyi tek alan olarak taşıdı; değeri
  nesnenin `ToString()` metni. `siparis.Id` üzerinden sorgu yazılamaz. Tutan tek alan iz kimliği;
  onu da OpenTelemetry, kaydın yazıldığı andaki `Activity`'den kendisi ekledi.
- **2, Serilog alışkanlığı.** `{@Siparis}` Serilog'da nesneyi alanlarına ayırır, Microsoft.Extensions.Logging'de
  ayırmaz. Alanın adı `@Siparis` oldu, nesne yine tek parça gitti. Laboratuvar `@Siparis` adlı alanın
  geldiğini ayrıca doğruluyor.
- **3, klasik çağrının üst sınırı.** Sözleşmenin adları şablona tek tek yazıldı ve `EventId` elle
  verildi: beş alan. Bu barındırıcıda `EnableRedaction` açık olduğu hâlde e-posta ham gitti; klasik
  çağrı veri sınıfı bilgisi taşımaz, redaktör neyi gizleyeceğini bilemez. Laboratuvar e-postanın ham
  geldiğini ayrıca doğruluyor.
- **4, sınıflandırma tek başına.** `[LoggerMessage]` ile `[LogProperties]` siparişi üç alana açtı,
  olay adı metot adından geldi. E-posta parametresi `[KisiselVeri]` ile işaretli, ama `EnableRedaction`
  çağrılmadı. Sonuç sızıntı değil kayıp oldu: genişletilmiş üretecin kayıt durumu sınıflandırılmış
  etiketleri ayrı bir dizide tutar ve sağlayıcılara açtığı listeye koymaz; o diziyi yalnızca
  `EnableRedaction`'ın kurduğu kaydedici okur. Laboratuvar e-posta alanının kayda hiç girmediğini
  ayrıca doğruluyor.
- **5, sözleşmenin tamamı.** Aynı metot, bu kez `EnableRedaction` ve `KisiselVeri` sınıfı için bir
  HMAC redaktörüyle: altı alanın altısı tuttu. 5, 6 ve 7'deki üç ayrı kayıt aynı belirteci taşıdı;
  aynı kullanıcının kayıtları e-postası görülmeden bir araya getirilebilir.
- **6, kuyruğa atılan iş.** İstek siparişi bir `Channel`'a yazıp 202 döndü; kaydı `BackgroundService`
  yazdı. İşçide `Activity` yok ve iz kimliği sıfır geldi; laboratuvar bunu ayrıca doğruluyor. Kayıt,
  onu doğuran istekle ilişkilendirilemiyor.
- **7, bağlamı taşımak.** İstek `Activity.Current.Context`'i iş emrine koydu, işçi bu bağlamı ebeveyn
  yaparak bir `Activity` başlattı. İşçinin kaydı isteğin iz kimliğini taşıdı.

## Çalıştır

```powershell
dotnet run
```

Veritabanı gerekmez. Laboratuvar `127.0.0.1` üzerinde rastgele portlarda iki gerçek Kestrel açar:
biri `EnableRedaction` olmadan (yalnızca 4. senaryo), biri HMAC redaktörüyle. HMAC anahtarı
laboratuvarda sabittir ve koddadır; gerçek bir uygulamada anahtar gizli bir depodan gelir.

## Neden bu sayılar sabit

Her istek, senaryoya özgü sabit bir iz kimliğini `traceparent` başlığıyla taşır. Dışa aktarıcı
`SimpleLogRecordExportProcessor` ile eşzamanlı çalışır; kayıt, yazıldığı çağrı dönmeden dışa
aktarılmış olur. Kuyruk senaryolarında laboratuvar, işçinin işi bitirdiğini ayrı bir kanaldan bekler.

Beklentiler koda gömülüdür:

- **olay adı:** klasik çağrıda `EventId` verilmezse ad yoktur; `[LoggerMessage]` adı metot adından
  alır
- **iz kimliği:** OpenTelemetry log kaydına o anki `Activity`'nin iz kimliğini koyar; ASP.NET Core
  isteğin `Activity`'sini `traceparent`'tan kurar; `BackgroundService` döngüsünde ortamda bir
  `Activity` yoktur
- **sipariş alanları:** `[LogProperties]` her özelliği `parametre.Özellik` adıyla ayrı bir etiket
  yapar; klasik şablonda alanın adı yer tutucunun adıdır
- **e-posta:** beklenen belirteç laboratuvarda redaktörden bağımsız hesaplanır: anahtar numarası
  `40:` ve ardından HMAC-SHA256(anahtar, UTF-16 `"<e-posta>:kullanici.eposta"`) çıktısının ilk 16
  baytının base64'ü. Alan adının değere eklenmesi `LoggerRedactionOptions.ApplyDiscriminator`'ın
  varsayılan (açık) davranışıdır: aynı değer farklı alanlarda farklı belirteç üretir.

Kurulum denetimleri: her yanıt 202 olmalı ve ucun gördüğü iz kimliği gönderilen iz kimliğiyle aynı
olmalı; her senaryoda dışa aktarıcıya sipariş kategorisinden tam olarak bir kayıt ulaşmalı; kuyruk
senaryolarında işçi aynı siparişi işlemiş olmalı. 1, 2, 3, 4 ve 6'daki ek denetimler okuma
notlarında geçiyor.

Süre ve bellek sütunları denetlenmez ve yazıda kullanılmaz. Laboratuvar üst üste beş kez koşturuldu
ve beşinde de aynı sayıları verdi.
