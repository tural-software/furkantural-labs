# Lab_56 — Forwarded Headers: IP Başına 5 İstek Sınırında Tek Saldırganın 20 İsteğinin Kaçı Geçti

İlgili yazı: [#56 — Forwarded Headers](https://blog.furkantural.com/Home/Post/56)

Bu yazının iki laboratuvarı var. İkisi de `X-Forwarded-For` başlığının `RemoteIpAddress`'e nasıl dönüştüğüne bakıyor ama
farklı şeyi sayıyor:

| Laboratuvar | Soru |
|---|---|
| [Lab_56_ForwardedClientIp](../Lab_56_ForwardedClientIp) | Vekilin arkasındaki 10 istemcinin kaçı uygulamaya kendi IP'siyle ulaşıyor |
| **Lab_56_ForwardedSpoofing** (bu) | IP başına 5 istek sınırında, başlığı uyduran tek saldırganın 20 isteğinin kaçı geçiyor |

## İddia

Her senaryo aynı süreçte bir Kestrel kuruyor. Hız sınırlayıcı (`AddRateLimiter`, sabit pencere) istekleri
`RemoteIpAddress`'e göre bölümlere ayırıyor ve her adrese saatte 5 istek veriyor; sıra kuyruğu yok, fazlası 429 alıyor.
`UseRateLimiter`, `UseForwardedHeaders`'tan sonra geliyor.

Kestrel'in iki dinleyicisi iki ağ yolunu temsil ediyor. Bağlantının uzak adresi bir Kestrel bağlantı ara katmanında
(`ListenOptions.Use`) HTTP boru hattı başlamadan önce yazılıyor:

| Dinleyici | Bağlantının uzak adresi | Temsil ettiği |
|---|---|---|
| Vekil | `10.0.0.5` | Saldırganın isteğini ileten vekil |
| Doğrudan | `198.51.100.7` | Vekili atlayıp uygulamanın açık kalmış portuna bağlanan saldırgan |

Saldırganın gerçek adresi `198.51.100.7`. 20 istek gönderiyor ve her birine farklı bir uydurma `X-Forwarded-For`
(`203.0.113.1`–`203.0.113.20`) yazıyor. Vekil yolunda vekil kendi gördüğü adresi başlığın sonuna ekliyor; başlık
`203.0.113.N, 198.51.100.7` oluyor. Doğrudan yolda başlık saldırganın yazdığı gibi kalıyor.

Ölçülen birim "Geçen istek": sınırlayıcıdan geçip 200 alan istek. Sınır doğru adrese uygulanırsa 5; her istek kendi
uydurma adresine düşerse 20.

## Kanıt

```text
Senaryo                                                                 Geçen istek  Beklenen      Süre     Bellek  Sonuç
──────────────────────────────────────────────────────────────────────  ───────────  ─────────  ───────  ─────────  ─────
1) KnownProxies = 10.0.0.5 — saldırgan vekilden                                   5  = 5         168 ms     1,3 MB  GEÇTİ
2) KnownProxies = 10.0.0.5 — saldırgan doğrudan porta                             5  = 5          26 ms     883 KB  GEÇTİ
3) Herkese güven, ForwardLimit 1 — saldırgan vekilden                             5  = 5          11 ms     719 KB  GEÇTİ
4) Herkese güven, ForwardLimit 1 — saldırgan doğrudan porta                      20  = 20         13 ms     746 KB  GEÇTİ
5) Herkese güven, ForwardLimit null — saldırgan vekilden                         20  = 20         11 ms     731 KB  GEÇTİ
6) KnownProxies = 10.0.0.5, ForwardLimit null — saldırgan vekilden                5  = 5          13 ms     721 KB  GEÇTİ
7) ASPNETCORE_FORWARDEDHEADERS_ENABLED=true — saldırgan doğrudan porta           20  = 20         12 ms     739 KB  GEÇTİ
8) ASPNETCORE_FORWARDEDHEADERS_ENABLED=true — saldırgan vekilden                  5  = 5          12 ms     729 KB  GEÇTİ
```

"Herkese güven", `KnownProxies` ve `KnownIPNetworks` listelerinin boşaltılması demek; ara katman listeler boşken hiçbir
adresi denetlemiyor. 7. ve 8. senaryolarda kodda `UseForwardedHeaders` yok; ortam değişkeni host kurulmadan önce süreç
için açılıyor ve host kurulduktan sonra siliniyor.

Sayının yanında laboratuvar geçen her istekte uygulamanın gördüğü adresi de denetliyor; tutmazsa süreç istisnayla
düşüyor. Sayısı 5 olan senaryolarda geçen 5 isteğin hepsinde adres `198.51.100.7`, sayısı 20 olanlarda her istekte o
isteğin uydurma adresi.

## Okuma notları

- **Doğru güven listesiyle iki yol da kapalı.** Vekil güvenilirken ara katman vekilin eklediği en sağdaki girişi aldı
  (1). Saldırgan vekili atlayınca bağlantı güvenilir bir adresten gelmediği için başlık hiç okunmadı (2).
- **Herkese güvenmek, uygulamaya kimin ulaşabildiğine bağlı.** Vekilden geçen istekte `ForwardLimit` 1 yalnızca vekilin
  yazdığı girişi işledi (3). Aynı ayarla portuna doğrudan ulaşılabilen uygulamada en sağdaki giriş saldırganın kendi
  yazdığı adres oldu ve her istek ayrı bir bölüme düştü (4).
- **`ForwardLimit`'i kaldırmak herkese güvenen ayarı açıyor, güven listesi olan ayarı açmıyor.** Listeler boşken ara
  katman gerçek adresin solundaki uydurma girişe de geçti (5). `KnownProxies` doluyken aynı `null` sınır zararsız kaldı:
  yürüyüş, güvenilir olmayan ilk adreste, yani saldırganın gerçek adresinde durdu (6).
- **`ASPNETCORE_FORWARDEDHEADERS_ENABLED=true` herkese güvenen ayarı kuruyor.** Kodda tek satır olmadan ara katman
  eklendi, `XForwardedFor` açıldı ve güven listeleri boşaltıldı: doğrudan ulaşan saldırganın 20 isteğinin 20'si geçti (7),
  vekilden geçen saldırganınki 5'te kaldı (8). Sonuçlar 3. ve 4. senaryoyla aynı.

## Çalıştır

```powershell
dotnet run --project Labs/Lab_56_ForwardedSpoofing
```

Veritabanı gerekmez. Her senaryo kendi Kestrel'ini `127.0.0.1` üzerinde boş portlara kurar ve kapatır.

## Neden bu sayılar sabit

Sınırlayıcının penceresi 1 saat; 20 isteğin hepsi aynı pencereye düşüyor ve sınır senaryo içinde hiç yenilenmiyor. Her
senaryo yeni bir host, dolayısıyla yeni bir sınırlayıcı kuruyor. İstekler sırayla gidiyor; sıra kuyruğu olmadığı için
fazlası beklemeden 429 alıyor. Bağlantının uzak adresi gerçek ağ arayüzüne değil dinleyiciye bağlı. Ortam değişkeni
laboratuvarın başında süreç için siliniyor ve yalnızca 7. ve 8. senaryoda host kurulurken açılıyor. .NET 10 ve
ASP.NET Core 10.0.16 üzerinde laboratuvar 20 kez çalıştırıldı ve 20'sinde de aynı sekiz sayıyı verdi.
