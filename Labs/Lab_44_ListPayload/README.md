# Lab_44 — Projeksiyon: Liste Yanıtının Baytı

İlgili yazı: [#44 — Projeksiyon](https://blog.furkantural.com/Home/Post/44)

Bu yazının iki laboratuvarı var ve her biri ayrı bir birim ölçüyor:

| Laboratuvar | Ölçülen |
|---|---|
| [Lab_44_ProjectionBytes](../Lab_44_ProjectionBytes) | SQL Server'dan bağlantıya gelen bayt |
| **Lab_44_ListPayload** (bu) | API'nin yazdığı JSON yanıtının baytı |

## İddia

Bir minimal API ucu en yeni 12 yazıyı JSON olarak döndürüyor. Yazılar ve içerikleri
[Lab_44_ProjectionBytes](../Lab_44_ProjectionBytes) ile aynı: 12 içerik toplam 192.000 karakter. Bu
karakterlerin 15.554'ü ASCII dışında (ı, ş, ğ, ü, ö, ç), 4.000'i HTML'ye duyarlı (`<`, `>`, `&`, `'`, `+`,
`` ` ``). Değişen şey iki eksen: yanıtta içeriğin kendisi mi yoksa yalnızca kart mı olduğu ve JSON'u hangi
kodlayıcının yazdığı. Ölçülen şey yanıt gövdesinin bayt sayısı. Her yanıt yeniden okunur ve kaynağa birebir
açıldığı denetlenir; yani kodlayıcılar yalnızca baytı değiştiriyor, metni değil.

## Kanıt

```text
Senaryo                                       Yanıt bayt  Beklenen          Süre     Bellek  Sonuç
────────────────────────────────────────────  ──────────  ─────────────  ───────  ─────────  ─────
1) Tam içerik, ASP.NET Core varsayılanı          212.994  207554–219554   114 ms     2,2 MB  GEÇTİ
2) Tam içerik, UnicodeRanges.All                 232.994  227554–239554    12 ms     1,8 MB  GEÇTİ
3) Tam içerik, elle JsonSerializer.Serialize     295.342  289770–301770    16 ms     3,0 MB  GEÇTİ
4) Liste kartı, ASP.NET Core varsayılanı           4.062  ≤ 12000           2 ms      63 KB  GEÇTİ
```

Okuma notları:

- **1, ASP.NET Core Türkçe harfleri kaçışlamaz.** Kodlayıcı ayarlanmadığında hem minimal API'ler
  (`Microsoft.AspNetCore.Http.Json.JsonOptions`) hem MVC (`SystemTextJsonOutputFormatter`)
  `JavaScriptEncoder.UnsafeRelaxedJsonEscaping` kullanır; çünkü yanıt HTML'ye gömülmez, doğrudan gövdeye
  yazılır. Türkçe harfler UTF-8'de 2 bayt, HTML'ye duyarlı karakterler olduğu gibi yazıldı. İçeriğin
  192.000 karakteri yanıtta 212.994 bayt.
- **2, "Türkçe karakterler bozulmasın" ayarı yanıtı büyüttü.** `JavaScriptEncoder.Create(UnicodeRanges.All)`
  Türkçe harfleri yine 2 bayt yazar; ama bu kodlayıcı HTML'ye duyarlı karakterleri kaçışlar. 4.000 karakterin
  her biri 1 yerine 6 bayt oldu: fark tam 20.000 bayt.
- **3, `ı` buradan gelir.** Yanıtı `JsonSerializer.Serialize(yazilar, JsonSerializerOptions.Web)` ile
  elle yazıp `Results.Text` ile dönmek ASP.NET Core'un kodlayıcı seçimini atlar. Kodlayıcı belirtilmediği için
  `JavaScriptEncoder.Default` çalışır: ASCII dışındaki her karakter ve HTML'ye duyarlı her karakter `\uXXXX`
  biçiminde 6 bayt.
- **4, kart.** Özet ve okuma süresi sunucuda hesaplandı, içerik yanıta girmedi: 4.062 bayt. Kodlayıcı
  seçenekleri tam içerik yanıtını en fazla birkaç on bin bayt oynatıyor; içeriği yanıttan çıkarmak 212.994'ü
  4.062'ye indiriyor.

## Çalıştır

```powershell
dotnet run
```

Veritabanı gerekmez. Laboratuvar iki minimal API sunucusunu `127.0.0.1` üzerinde rastgele portlarda başlatır,
istekleri kendisi gönderir ve sonunda sunucuları kapatır.

## Neden bu sayılar sabit

Yazılar koddan üretilir; her içerik aynı altı paragrafın farklı bir yerinden başlayıp tam 16.000 karakterde
kesilir. Yanıt sıkıştırılmaz ve istemci gövdeyi olduğu gibi okur.

Beklentiler ölçümden değil şu gerekçeden gelir ve koda gömülüdür. 192.000 içerik karakteri, 15.554 ASCII dışı
karakter ve 4.000 HTML'ye duyarlı karakter çalışma anında sayılır; diğer alanlar, satır sonu kaçışları ve JSON
söz dizimi için kart başına 1 KB pay bırakılır:

- 1: ASCII dışı karakter 2 bayt → 192.000 + 15.554 = 207.554 ile 12.000 fazlası arası.
- 2: buna HTML'ye duyarlı her karakter için 5 bayt eklenir → 207.554 + 20.000 = 227.554 ile 12.000 fazlası arası.
- 3: ASCII dışı ve HTML'ye duyarlı her karakter 6 bayt → 192.000 + 5 × 15.554 + 5 × 4.000 = 289.770 ile 12.000
  fazlası arası.
- 4: kart başına 1 KB'tan az → en fazla 12.000.

Laboratuvarın ilk hâli ASP.NET Core'un varsayılan kodlayıcısının Türkçe harfleri kaçışladığını varsayıyordu ve
1. senaryoda kaldı. Varsayım ASP.NET Core kaynak kodundan (`JsonOptions.cs`,
`SystemTextJsonOutputFormatter.cs`) doğrulanıp düzeltildi; beklentiler düzeltilmiş gerekçeden yeniden kuruldu.

Süre ve bellek sütunları denetlenmez ve yazıda kullanılmaz. Laboratuvar son hâliyle üst üste beş kez
koşturuldu ve beşinde de aynı sayıları verdi.
