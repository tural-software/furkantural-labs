# Lab_44 — Projeksiyon: Liste Yanıtının Baytı

İlgili yazı: [#44 — Projeksiyon](https://blog.furkantural.com/Home/Post/44)

Bu yazının iki laboratuvarı var ve her biri ayrı bir birim ölçüyor:

| Laboratuvar | Ölçülen |
|---|---|
| [Lab_44_ProjectionBytes](../Lab_44_ProjectionBytes) | SQL Server'dan bağlantıya gelen bayt |
| **Lab_44_ListPayload** (bu) | API'nin yazdığı JSON yanıtının baytı |

## İddia

Bir API ucu en yeni 12 yazıyı JSON olarak döndürüyor. Yazılar ve içerikleri
[Lab_44_ProjectionBytes](../Lab_44_ProjectionBytes) ile aynı: 12 içerik toplam 192.000 karakter. Bu
karakterlerin 15.554'ü ASCII dışında (ı, ş, ğ, ü, ö, ç), 4.000'i HTML'ye duyarlı (`<`, `>`, `&`, `'`, `+`,
`` ` ``). Değişen şey iki eksen: yanıtta içeriğin kendisi mi yoksa yalnızca kart mı olduğu ve JSON'u hangi
yolun, hangi kodlayıcıyla yazdığı. Ölçülen şey sıkıştırılmamış yanıt gövdesinin bayt sayısı. Her yanıt yeniden
okunur ve kaynağa birebir açıldığı denetlenir; yani kodlayıcılar yalnızca baytı değiştiriyor, metni değil.

## Kanıt

```text
Senaryo                                              Yanıt bayt  Beklenen          Süre     Bellek  Sonuç
───────────────────────────────────────────────────  ──────────  ─────────────  ───────  ─────────  ─────
1) Minimal API, nesne döndür (varsayılan)               212.994  207554–219554   135 ms     2,1 MB  GEÇTİ
2) Minimal API, UnicodeRanges.All                       232.994  227554–239554    17 ms     1,8 MB  GEÇTİ
3) Elle JsonSerializer.Serialize + Results.Text         295.342  289770–301770    16 ms     2,7 MB  GEÇTİ
4) Results.Json(yazilar, JsonSerializerOptions.Web)     295.342  289770–301770     4 ms     2,0 MB  GEÇTİ
5) MVC, Ok(yazilar)                                     212.994  207554–219554    19 ms     1,6 MB  GEÇTİ
6) MVC, Json(yazilar) — JsonResult                      295.342  289770–301770     5 ms     1,6 MB  GEÇTİ
7) Liste kartı, minimal API varsayılanı                   4.062  ≤ 12000           3 ms      36 KB  GEÇTİ
```

Okuma notları:

- **1 ve 5, ASP.NET Core'un nesne yazan yolları Türkçe harfleri kaçışlamaz.** Kodlayıcı ayarlanmadığında
  minimal API'lerin `Microsoft.AspNetCore.Http.Json.JsonOptions`'ı `JavaScriptEncoder.UnsafeRelaxedJsonEscaping`
  ile gelir; MVC'de `ObjectResult`'ı yazan `SystemTextJsonOutputFormatter` da kodlayıcı boşsa bu kodlayıcıya
  düşer. Kaynaktaki gerekçe: çıktı HTML'ye gömülmez, doğrudan yanıta yazılır. Türkçe harfler UTF-8'de 2 bayt,
  HTML'ye duyarlı karakterler olduğu gibi yazıldı: 192.000 karakter, 212.994 bayt.
- **2, "Türkçe karakterler bozulmasın" ayarı yanıtı büyüttü.** `JavaScriptEncoder.Create(UnicodeRanges.All)`
  Türkçe harfleri yine 2 bayt yazar; ama bu kodlayıcı HTML'ye duyarlı karakterleri kaçışlar. 4.000 karakterin
  her biri 1 yerine 6 bayt oldu: fark tam 20.000 bayt.
- **3, 4 ve 6, `\u0131` buradan gelir.** Üçü de kodlayıcısı belirtilmemiş seçeneklerle yazıyor ve
  System.Text.Json o durumda `JavaScriptEncoder.Default` kullanır: ASCII dışındaki her karakter ve HTML'ye
  duyarlı her karakter `\uXXXX` biçiminde 6 bayt.
  - 3: yanıt `JsonSerializer.Serialize(yazilar, JsonSerializerOptions.Web)` ile elle yazılıp `Results.Text`
    ile dönüyor; çerçeve serileştirmeye hiç girmiyor.
  - 4: yanıtı çerçeve yazıyor ama `Results.Json`'a seçenek verildiği için o seçenekler olduğu gibi kullanılıyor;
    `ConfigureHttpJsonOptions` ile ayarlanan seçenekler yalnızca seçenek verilmediğinde devreye girer.
  - 6: MVC'de `Json(...)`'ın döndürdüğü `JsonResult`'ı `SystemTextJsonResultExecutor` yazar ve MVC
    `JsonOptions.JsonSerializerOptions`'ı olduğu gibi kullanır; formatter'daki gevşek kodlayıcıya düşme burada
    yok. Aynı uygulamada `Ok(yazilar)` 212.994, `Json(yazilar)` 295.342 bayt yazdı.
- **7, kart.** Özet ve okuma süresi sunucuda hesaplandı, içerik yanıta girmedi: 4.062 bayt. Yol ve kodlayıcı
  seçimi tam içerik yanıtını 212.994 ile 295.342 arasında oynatıyor; içeriği yanıttan çıkarmak 4.062'ye indiriyor.

## Çalıştır

```powershell
dotnet run
```

Veritabanı gerekmez. Laboratuvar üç sunucuyu (iki minimal API, bir MVC) `127.0.0.1` üzerinde rastgele
portlarda başlatır, istekleri kendisi gönderir ve sonunda sunucuları kapatır.

## Neden bu sayılar sabit

Yazılar koddan üretilir; her içerik aynı altı paragrafın farklı bir yerinden başlayıp tam 16.000 karakterde
kesilir. Yanıt sıkıştırılmaz ve istemci gövdeyi olduğu gibi okur. İçerik altı paragrafın tekrarı olduğu için
sıkıştırılmış bir ölçüm gerçek metni temsil etmezdi; laboratuvar sıkıştırmayı ölçmüyor.

Beklentiler ölçümden değil şu gerekçeden gelir ve koda gömülüdür. 192.000 içerik karakteri, 15.554 ASCII dışı
karakter ve 4.000 HTML'ye duyarlı karakter çalışma anında sayılır; diğer alanlar, satır sonu kaçışları ve JSON
söz dizimi için kart başına 1 KB pay bırakılır:

- 1 ve 5: ASCII dışı karakter 2 bayt → 192.000 + 15.554 = 207.554 ile 12.000 fazlası arası.
- 2: buna HTML'ye duyarlı her karakter için 5 bayt eklenir → 207.554 + 20.000 = 227.554 ile 12.000 fazlası arası.
- 3, 4 ve 6: ASCII dışı ve HTML'ye duyarlı her karakter 6 bayt → 192.000 + 5 × 15.554 + 5 × 4.000 = 289.770 ile
  12.000 fazlası arası.
- 7: kart başına 1 KB'tan az → en fazla 12.000.

Laboratuvarın ilk hâli ASP.NET Core'un varsayılan kodlayıcısının Türkçe harfleri kaçışladığını varsayıyordu ve
ilk senaryoda kaldı. Varsayım ASP.NET Core kaynak kodundan (`JsonOptions.cs`,
`SystemTextJsonOutputFormatter.cs`) doğrulanıp düzeltildi; beklentiler düzeltilmiş gerekçeden yeniden kuruldu.
Dördüncü, beşinci ve altıncı senaryolar yazının editör denetiminden sonra eklendi; beklentileri
`HttpResultsHelper.cs` ve `SystemTextJsonResultExecutor.cs` okunarak ölçümden önce yazıldı.

Süre ve bellek sütunları denetlenmez ve yazıda kullanılmaz. Laboratuvar son hâliyle üst üste beş kez
koşturuldu ve beşinde de aynı sayıları verdi.
