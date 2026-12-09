# Lab_41 — Source-Generated Logging, Part 2: Log Sözleşmesi Testi

İlgili yazı: [#41 — Source-Generated Logging, Part 2](https://blog.furkantural.com/Home/Post/41) ·
Part 1: [#40](https://blog.furkantural.com/Home/Post/40)

Bu yazının dört laboratuvarı var. Her biri ayrı bir proje tarzında kurulu ve ayrı bir birim ölçüyor:

| Laboratuvar | Proje tarzı | Ölçülen |
|---|---|---|
| [Lab_41_GeneratorCost](../Lab_41_GeneratorCost) | Konsol uygulaması | Çağrı başına ayrılan bayt |
| [Lab_41_RequestBuffer](../Lab_41_RequestBuffer) | Web API + arka plan işçisi | Dışa aktarıcıya ulaşan kayıt |
| [Lab_41_BatchTracing](../Lab_41_BatchTracing) | Worker servisi | Gönderime bağlı kalan istek izi |
| **Lab_41_LogContractTests** (bu) | xUnit test projesi | Kırmızıya dönen test koşusu |

## İddia

Yazı 40 "log çağrısını *yazıldı mı* diye değil, *dışa aktarıcıya hangi alanlarla ulaştı* diye test
edin" diye bitiyordu. Bu laboratuvar o testi yazıyor ve neyi yakaladığını sayıyor.

`SiparisServisi` siparişi şu metotla kaydediyor:

```csharp
[LoggerMessage(LogLevel.Information, "Sipariş alındı")]
public static partial void SiparisAlindi(
    this ILogger logger, [LogProperties] Siparis siparis, [TagName("kullanici.eposta")][KisiselVeri] string eposta);
```

Testler kaydı `Microsoft.Extensions.Diagnostics.Testing` paketindeki `FakeLogCollector`'dan okuyor.
Test kapsayıcısı `AddFakeLogging()`, `EnableRedaction()` ve bir HMAC redaktörüyle kuruluyor. İki test
var:

- **saf test:** `Assert.Single(kayitlar, k => k.Level == LogLevel.Information)`; "bir kayıt yazıldı mı"
- **sözleşme testi:** olay adı, seviye, `siparis.Id`, `siparis.Tutar`, `siparis.Adet`, e-postanın HMAC
  belirteci ve e-postanın hiçbir alanda ham geçmemesi

İki test de doğru kayda ve altı bozuk sürüme karşı koşuyor. Her bozuk sürüm doğrusundan tek bir
noktada ayrılıyor:

| Bozulma | Tek fark |
|---|---|
| `EtiketAdi` | `[TagName]` yok; alanın adı parametre adından gelir: `eposta` |
| `Siniflandirma` | `[KisiselVeri]` yok; e-posta sınıflandırılmamış bir alan |
| `NesneAcilmadi` | `[LogProperties]` yok; sipariş tek alan |
| `Seviye` | `LogLevel.Debug` |
| `OlayAdi` | metodun adı `SiparisKaydedildi` |
| `RedaksiyonKaydi` | metot doğru, kapsayıcıda `EnableRedaction()` yok |

Ölçülen, kırmızıya dönen test koşusu sayısı.

## Kanıt

```text
Senaryo                         Kırmızı koşu  Beklenen      Süre     Bellek  Sonuç
──────────────────────────────  ────────────  ─────────  ───────  ─────────  ─────
1) Saf test, doğru kayıt                   0  = 0          81 ms     265 KB  GEÇTİ
2) Saf test, 6 bozulma                     1  = 1           2 ms     457 KB  GEÇTİ
3) Sözleşme testi, doğru kayıt             0  = 0           0 ms      77 KB  GEÇTİ
4) Sözleşme testi, 6 bozulma               6  = 6           1 ms     433 KB  GEÇTİ
```

Laboratuvarın kendi notları (ölçümden üretilir):

```text
2) Kırmızıya dönen: Seviye. Yeşil geçen: EtiketAdi, Siniflandirma, NesneAcilmadi, OlayAdi, RedaksiyonKaydi.
4) EtiketAdi        → Expected: "41:jlYOm1SbSdkyCCfGKY0KAA==", Actual: null
   Siniflandirma    → Expected: "41:jlYOm1SbSdkyCCfGKY0KAA==", Actual: "ayse@example.com"
   NesneAcilmadi    → Expected: "1001", Actual: null
   Seviye           → Assert.Single() Failure: The collection was empty
   OlayAdi          → Expected: "SiparisAlindi", Actual: "SiparisKaydedildi"
   RedaksiyonKaydi  → Expected: "41:jlYOm1SbSdkyCCfGKY0KAA==", Actual: null
```

Okuma notları:

- **Saf test altı bozulmadan birini yakaladı:** seviyeyi, çünkü koşulunda seviyeyi soruyor. Debug
  kaydı zaten `FakeLogger`'a hiç ulaşmadı; `AddLogging`'in varsayılan en düşük seviyesi Information.
  Kalan beş bozulmada kayıt yazıldı ve saf test yeşil geçti.
- **Sözleşme testi altısını da kendi denetiminde yakaladı.** Her satır, bozulmanın ilk takıldığı
  doğrulamayı ve orada beklenen ile bulunan değeri gösteriyor.
- **En pahalı bozulma `Siniflandirma`.** `[KisiselVeri]` unutulunca e-posta alana ham yazıldı. Saf test
  bunu görmedi; sözleşme testi belirteç yerine e-postanın kendisini buldu.
- **`RedaksiyonKaydi` sızıntı değil kayıp.** Lab_40'ta görüldüğü gibi, `EnableRedaction` yokken
  sınıflandırılmış alan kayda hiç girmiyor. Kayıt yine yazıldığı için saf test yeşil.
- `FakeLogRecord.StructuredState` alanları metin olarak saklar. Sınıflandırılmış alanın değeri kayıt
  yakalanırken metne çevrilir; HMAC o anda hesaplanır ve test belirteci doğrudan karşılaştırabilir.

## Çalıştır

```powershell
dotnet run
```

xUnit v3 test projeleri kendi başına çalışan uygulamalardır: `dotnet run` üç testi koşturur, kanıt
tablosunu basar ve testlerden biri kırmızıysa sıfırdan farklı kodla çıkar. .NET 10 SDK'sında
`dotnet test` ancak `global.json` ile Microsoft.Testing.Platform'a geçilmişse çalışır; bu depo o ayarı
yapmaz.

## Neden bu sayılar sabit

Her koşu yeni bir `ServiceProvider` ve yeni bir `FakeLogCollector` kurar; koşular birbirinin kaydını
görmez. Beklenen HMAC belirteci redaktörden değil, testin içinde `HMACSHA256` ile bağımsız hesaplanır.
Kanıt tablosu aynı iki test metodunu (`KayitDenetimleri.KayitYazildi` ve
`KayitDenetimleri.SozlesmeyeUyuyor`) doğru kayda ve bozuk sürümlere karşı çağırır ve fırlatılan
`XunitException`'ları sayar; okura gösterilen test ile ölçülen test aynı koddur.

Süre ve bellek sütunları denetlenmez ve yazıda kullanılmaz. Laboratuvar üst üste beş kez koşturuldu ve
beşinde de aynı sayıları verdi.
