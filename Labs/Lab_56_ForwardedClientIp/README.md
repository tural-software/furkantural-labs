# Lab_56 — Forwarded Headers: Vekilin Arkasındaki 10 İstemcinin Kaçı Uygulamaya Kendi IP'siyle Ulaştı

İlgili yazı: [#56 — Forwarded Headers](https://blog.furkantural.com/Home/Post/56)

Bu yazının iki laboratuvarı var. İkisi de `X-Forwarded-For` başlığının `RemoteIpAddress`'e nasıl dönüştüğüne bakıyor ama
farklı şeyi sayıyor:

| Laboratuvar | Soru |
|---|---|
| **Lab_56_ForwardedClientIp** (bu) | Vekilin arkasındaki 10 istemcinin kaçı uygulamaya kendi IP'siyle ulaşıyor |
| [Lab_56_ForwardedSpoofing](../Lab_56_ForwardedSpoofing) | IP başına 5 istek sınırında, başlığı uyduran tek saldırganın 20 isteğinin kaçı geçiyor |

## İddia

Her senaryo aynı süreçte bir Kestrel kuruyor. Kestrel'in iki dinleyicisi var ve her biri bir ağ yolunu temsil ediyor:

| Dinleyici | Bağlantının uzak adresi | Temsil ettiği |
|---|---|---|
| Yerel vekil | `127.0.0.1` (dokunulmadı) | Uygulamayla aynı makinedeki vekil |
| Ağdaki vekil | `10.0.0.5` | Başka bir makinedeki vekil |

İkinci dinleyicide adres bir Kestrel bağlantı ara katmanında (`ListenOptions.Use`) değiştiriliyor, yani HTTP boru hattı
başlamadan önce. Uygulama bu adresi bağlantının kendi adresi olarak görüyor; arada başlık yok.

10 istemci (`203.0.113.1`–`203.0.113.10`) birer istek gönderiyor. Vekil her isteğe istemcinin adresini
`X-Forwarded-For`'un sonuna ekleyerek iletiyor. CDN'li senaryolarda istek iki atlamadan geçiyor: CDN istemcinin
adresini, vekil CDN'in adresini (`192.0.2.10`) ekliyor ve başlık `203.0.113.N, 192.0.2.10` oluyor. Uç, uygulamanın
gördüğü `RemoteIpAddress`'i döndürüyor.

Ölçülen birim "Doğru IP": uygulamaya istemcinin kendi adresiyle ulaşan istek.

## Kanıt

```text
Senaryo                                                                       Doğru IP  Beklenen      Süre     Bellek  Sonuç
────────────────────────────────────────────────────────────────────────────  ────────  ─────────  ───────  ─────────  ─────
1) UseForwardedHeaders yok — vekil aynı makinede                                     0  = 0         188 ms     1,2 MB  GEÇTİ
2) UseForwardedHeaders(), seçenek verilmedi — vekil aynı makinede                    0  = 0          23 ms     889 KB  GEÇTİ
3) ForwardedHeaders = XForwardedFor — vekil aynı makinede                           10  = 10         11 ms     662 KB  GEÇTİ
4) ForwardedHeaders = XForwardedFor — vekil 10.0.0.5'te                              0  = 0           7 ms     681 KB  GEÇTİ
5) KnownProxies'e 10.0.0.5 eklendi                                                  10  = 10          5 ms     665 KB  GEÇTİ
6) CDN + vekil — ForwardLimit 1 (varsayılan)                                         0  = 0           5 ms     662 KB  GEÇTİ
7) CDN + vekil — ForwardLimit 2, CDN ağı güven listesinde değil                      0  = 0           6 ms     668 KB  GEÇTİ
8) CDN + vekil — ForwardLimit 2, CDN ağı KnownIPNetworks'te                         10  = 10          6 ms     669 KB  GEÇTİ
9) 5. senaryonun ayarı, IP'yi okuyan ara katman UseForwardedHeaders'tan önce         0  = 0           6 ms     662 KB  GEÇTİ
```

Sayının yanında laboratuvar, istemcinin adresiyle ulaşmayan her istekte uygulamanın hangi adresi gördüğünü de
denetliyor; beklenen yanlış adres değilse süreç istisnayla düşüyor:

| Senaryo | Uygulamanın gördüğü |
|---|---|
| 1, 2 | `127.0.0.1` (vekil) |
| 4, 9 | `10.0.0.5` (vekil) |
| 6, 7 | `192.0.2.10` (CDN) |

## Okuma notları

- **`UseForwardedHeaders()` tek başına hiçbir şey yapmıyor.** `ForwardedHeadersOptions.ForwardedHeaders`'ın varsayılanı
  `None`; ara katman hatta ama işleyeceği başlık yok (2). Sonuç ara katmanın hiç olmadığı 1. senaryoyla aynı.
- **Varsayılan güven listesi yalnızca geri döngü adresleri.** `KnownProxies`'te `::1`, `KnownIPNetworks`'te
  `127.0.0.0/8` var. Vekil aynı makinedeyken başlık kabul edildi (3); vekil `10.0.0.5`'e taşınınca aynı ayarla başlık
  yok sayıldı (4). Hata da uyarı da yok; uygulama vekilin adresini istemcinin adresi sanmaya devam ediyor.
- **Başlık sağdan sola işleniyor ve `ForwardLimit` varsayılan olarak 1.** İki atlamalı yolda en sağdaki giriş CDN'in
  adresi; ara katman yalnızca onu aldı (6).
- **`ForwardLimit`'i artırmak yetmiyor.** Ara katman bir sonraki girişe geçmeden önce elindeki adresin güvenilir olup
  olmadığına bakıyor. CDN'in adresi listede olmadığı için yürüyüş CDN'de durdu (7); CDN ağı `KnownIPNetworks`'e
  eklenince istemcinin adresine ulaştı (8).
- **Sıra önemli.** `UseForwardedHeaders`, adresi okuyan her şeyden önce gelmeli. Önce gelen ara katman (günlük, hız
  sınırlayıcı, kimlik doğrulama) adresi değişmeden önce okuyor ve 10 isteğin 10'unda vekili görüyor (9).

## Çalıştır

```powershell
dotnet run --project Labs/Lab_56_ForwardedClientIp
```

Veritabanı gerekmez. Her senaryo kendi Kestrel'ini `127.0.0.1` üzerinde boş portlara kurar ve kapatır.

## Neden bu sayılar sabit

İstekler sırayla gidiyor ve sonucu yalnızca bağlantının uzak adresi, başlığın içeriği ve ara katmanın seçenekleri
belirliyor; zamanlayıcı ya da paralellik yok. Bağlantının uzak adresi gerçek ağ arayüzüne değil dinleyiciye bağlı,
bu yüzden makinenin ağ ayarı sonucu değiştirmiyor. `ASPNETCORE_FORWARDEDHEADERS_ENABLED` ortam değişkeni ara katmanı
kendiliğinden ekleyebildiği için laboratuvar onu başta süreç için siliyor. .NET 10 ve ASP.NET Core 10.0.16 üzerinde
laboratuvar 20 kez çalıştırıldı ve 20'sinde de aynı dokuz sayıyı verdi.
