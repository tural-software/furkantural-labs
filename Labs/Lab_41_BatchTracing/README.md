# Lab_41 — Source-Generated Logging, Part 2: Toplu Gönderimde İz

İlgili yazı: [#41 — Source-Generated Logging, Part 2](https://blog.furkantural.com/Home/Post/41) ·
Part 1: [#40](https://blog.furkantural.com/Home/Post/40)

Bu yazının dört laboratuvarı var. Her biri ayrı bir proje tarzında kurulu ve ayrı bir birim ölçüyor:

| Laboratuvar | Proje tarzı | Ölçülen |
|---|---|---|
| [Lab_41_GeneratorCost](../Lab_41_GeneratorCost) | Konsol uygulaması | Çağrı başına ayrılan bayt |
| [Lab_41_RequestBuffer](../Lab_41_RequestBuffer) | Web API + arka plan işçisi | Dışa aktarıcıya ulaşan kayıt |
| **Lab_41_BatchTracing** (bu) | Worker servisi | Gönderime bağlı kalan istek izi |
| [Lab_41_LogContractTests](../Lab_41_LogContractTests) | xUnit test projesi | Kırmızıya dönen test koşusu |

## İddia

[Lab_40_TelemetryFields](../Lab_40_TelemetryFields) kuyruğa bırakılan tek bir işin izini, isteğin
`ActivityContext`'ini iş emrine koyup işçide ebeveyn yaparak korudu. Birden çok isteğin işini tek
gönderimde yollayan bir yayıncının tek ebeveyni yoktur. Bu laboratuvar o durumu ölçüyor.

Beş istek (`Lab_41.Istek` kaynağından, kök ve örneklenmiş `Server` etkinlikleri) birer işi bir
`Channel`'a bırakıp bitiyor. Worker servisindeki `TopluYayinci` beş işi topluyor ve tek bir
`Toplu gönderim` etkinliğinde yayımlıyor; gönderimin sonunda bir Information kaydı yazıyor. Değişen
şey, iz bağlamının nasıl taşındığı.

Ölçülen birim **istek izi**, iki yönden:

- **gönderimden isteğe:** gönderimin span'ından (ebeveyni ve bağlantıları) kaç isteğin izine ulaşılıyor
- **istekten gönderime:** isteğin iz kimliğiyle arayınca kaç istekte gönderime ait bir span ya da kayıt
  bulunuyor

## Kanıt

```text
Senaryo                                                                İstek izi  Beklenen      Süre     Bellek  Sonuç
─────────────────────────────────────────────────────────────────────  ─────────  ─────────  ───────  ─────────  ─────
1) Bağlam taşınmadı: istek izinden bulunan gönderim                            0  = 0         470 ms     596 KB  GEÇTİ
2) İlk işin bağlamı ebeveyn: istek izinden bulunan gönderim                    1  = 1           9 ms     476 KB  GEÇTİ
3) 5 ActivityLink: gönderim span'ından ulaşılan istek izi                      5  = 5           6 ms     383 KB  GEÇTİ
4) 5 ActivityLink: istek izinden bulunan gönderim                              0  = 0           0 ms       1 KB  GEÇTİ
5) Bağlantı + öğe başına alt etkinlik: istek izinden bulunan gönderim          5  = 5           3 ms     388 KB  GEÇTİ
6) Aynısı: gönderim span'ından ulaşılan istek izi                              5  = 5           0 ms      424 B  GEÇTİ
7) Satıra yazılan traceparent'tan kurulan bağlantılar                          5  = 5           5 ms     383 KB  GEÇTİ
```

Okuma notları:

- **1, bağlam yok.** İşçide `Activity` yok; gönderim yeni bir izin kökü oldu. Hiçbir isteğin izinde
  görünmüyor.
- **2, ilk işin bağlamı ebeveyn.** Lab_40'taki düzeltme olduğu gibi uygulandı. Gönderim ilk isteğin
  izine girdi; kalan dört istek onu hiç görmüyor.
- **3 ve 4, `ActivityLink`.** Gönderim kendi izinin kökü; her isteğin bağlamı ona bağlantı olarak
  eklendi:

  ```csharp
  using var gonderim = Kaynak.StartActivity("Toplu gönderim", ActivityKind.Producer,
      parentContext: default, links: baglamlar.Where(b => b != default).Select(b => new ActivityLink(b)));
  ```

  Gönderimden beş isteğe de ulaşılıyor. Ters yönde sonuç 0: bağlantı yalnızca gönderimin span'ında
  duruyor. Bir isteğin iz kimliğiyle aranınca ne gönderimin span'ı ne de gönderim kaydı çıkıyor.
- **5 ve 6, öğe başına alt etkinlik.** Gönderimin içinde her iş için, ebeveyni o isteğin bağlamı olan
  kısa bir etkinlik açıldı; işin kaydı onun içinde yazıldı. Alt etkinlik de gönderime bir bağlantı
  taşıyor. Her isteğin izinde artık kendi işinin span'ı ve kaydı var; gönderimin bağlantıları da yerinde.
  İki yön birlikte tuttu.
- **7, satırdaki traceparent.** İş, `ActivityContext` yerine bir tablo satırının sütunu gibi yalnızca bir
  metin taşıdı: istekteki `Activity.Id`, yani W3C `traceparent` (`00-<iz>-<span>-<bayraklar>`). Yayıncı
  bağlamı `ActivityContext.TryParse` ile geri kurdu ve bağlantılar beş isteğe de ulaştı. Laboratuvar
  gerçek bir tablo kullanmıyor; ölçülen, bağlamın metne çevrilip geri kurulması.

## Çalıştır

```powershell
dotnet run
```

Veritabanı ve sunucu gerekmez.

## Neden bu sayılar sabit

Her senaryo kendi worker servisi örneğinde, kendi dışa aktarıcılarıyla koşar. İstek etkinlikleri
servis başladıktan sonra oluşturulur; laboratuvar her birinin kök ve örneklenmiş olduğunu denetler.
Yayıncı tam beş iş topladığında yayımlar; kanal tamamlanınca biter ve laboratuvar bunu bekler.
`SimpleActivityExportProcessor` ve `SimpleLogRecordExportProcessor` dışa aktarımı etkinliğin
kapandığı ve kaydın yazıldığı anda yapar; ölçüm, servis durduktan sonra okunur. Her koşuda tek bir
`Toplu gönderim` span'ı olması da denetlenir.

Süre ve bellek sütunları denetlenmez ve yazıda kullanılmaz. Laboratuvar üst üste beş kez koşturuldu ve
beşinde de aynı sayıları verdi.
