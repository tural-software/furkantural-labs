# Lab_57 — JWT ClockSkew: Süresi 0,5–9,5 Dakika Önce Dolmuş 10 Token'ın Kaçı 200 Aldı

İlgili yazı: [#57 — JWT Ömrü](https://blog.furkantural.com/Home/Post/57)

Bu yazının iki laboratuvarı var. İkisi de bir JWT'nin üzerinde yazan süreden ne kadar farklı yaşadığına bakıyor ama
farklı şeyi sayıyor:

| Laboratuvar | Soru |
|---|---|
| **Lab_57_JwtClockSkew** (bu) | Süresi dolmuş ya da henüz başlamamış 10 token'ın kaçı JwtBearer'dan 200 alıyor |
| [Lab_57_JwtRevocation](../Lab_57_JwtRevocation) | Çıkıştan sonra giden 10 isteğin kaçı 200 alıyor |

## İddia

Her senaryo aynı süreçte bir Kestrel kuruyor. Kimlik doğrulama `AddJwtBearer` ile, korumalı uç `RequireAuthorization`
ile. `TokenValidationParameters`'ta yalnızca yayıncı, hedef kitle ve imza anahtarı yazılı; senaryo bunun üstünde tek
bir ayarı değiştiriyor.

Ölçümden önce korumalı uca şu an geçerli bir token gidiyor; 200 almazsa laboratuvar istisnayla düşüyor. Ardından 10
token gidiyor. Her token 15 dakikalık; aralarındaki tek fark zaman:

| Senaryo türü | 1. token | 2. token | … | 10. token |
|---|---|---|---|---|
| Süresi dolmuş | `exp` 0,5 dk önce | `exp` 1,5 dk önce | … | `exp` 9,5 dk önce |
| `nbf` ileride | `nbf` 0,5 dk sonra | `nbf` 1,5 dk sonra | … | `nbf` 9,5 dk sonra |

Ölçülen birim "Kabul edilen": 200 alan token. Süre denetimi tam olsaydı her senaryoda 0 olurdu.

## Kanıt

```text
Senaryo                                       Kabul edilen  Beklenen      Süre     Bellek  Sonuç
────────────────────────────────────────────  ────────────  ─────────  ───────  ─────────  ─────
1) Varsayılan ayar — süresi dolmuş                       5  = 5         297 ms     1,9 MB  GEÇTİ
2) ClockSkew = TimeSpan.Zero — süresi dolmuş             0  = 0          33 ms     1,4 MB  GEÇTİ
3) ClockSkew = 1 dk — süresi dolmuş                      1  = 1          16 ms     1,1 MB  GEÇTİ
4) ValidateLifetime = false — süresi dolmuş             10  = 10         15 ms     1,1 MB  GEÇTİ
5) Varsayılan ayar — nbf ileride                         5  = 5          16 ms     1,1 MB  GEÇTİ
6) ClockSkew = TimeSpan.Zero — nbf ileride               0  = 0          16 ms     1,1 MB  GEÇTİ
7) ClockSkew = 1 dk — nbf ileride                        1  = 1          16 ms     1,1 MB  GEÇTİ
```

Sayının yanında laboratuvar reddedilen her token'ın gerekçesini de denetliyor: 401'in `WWW-Authenticate` başlığında
süresi dolmuşlar için `The token expired at`, `nbf`'si ileride olanlar için `The token is not valid before` yazmıyorsa
süreç istisnayla düşüyor. Yani 0 ve 1, imza ya da yayıncı hatasından değil, süre denetiminden geliyor.

## Okuma notları

- **Varsayılan pay 5 dakika.** `ClockSkew`'e dokunulmayan ayar süresi 4,5 dakika önce dolmuş token'ı geçirdi,
  5,5 dakika önce dolmuşu geçirmedi (1). Token üzerinde yazan bitişten sonra 5 dakikaya kadar kabul ediliyor.
- **`TimeSpan.Zero` payı kaldırıyor.** 30 saniye önce dolan token da reddedildi (2); 1 dakikalık payda yalnızca o
  geçti (3).
- **`ValidateLifetime = false` süreyi hiç denetlemiyor.** 9,5 dakika önce dolmuş token da 200 aldı (4); pay ne olursa
  olsun sonuç bu.
- **Pay iki yöne işliyor.** Varsayılan ayar 4,5 dakika sonra geçerli olacak token'ı şimdiden kabul etti (5). Payın
  var olma sebebi bu: token'ı veren ile doğrulayan iki ayrı makineyse saatleri arasındaki fark. `TimeSpan.Zero`
  saati 30 saniye ileri giden bir yayıncının az önce verdiği token'ı da reddetti (6); 1 dakikalık pay onu kabul edip
  daha büyük farkı reddetti (7).

## Çalıştır

```powershell
dotnet run --project Labs/Lab_57_JwtClockSkew
```

Veritabanı gerekmez. Her senaryo kendi Kestrel'ini `127.0.0.1` üzerinde boş bir porta kurar ve kapatır.

## Neden bu sayılar sabit

Token'ların zamanı senaryonun başında okunan saate göre yazılıyor ve en yakın token pay sınırından 30 saniye uzakta;
bir senaryo 1 saniyeden kısa sürüyor. `exp` ve `nbf` saniyeye yuvarlanıyor, bu da sınıra olan uzaklığı en fazla 1
saniye değiştiriyor. İmza anahtarı her çalıştırmada yeniden üretiliyor ama aynı çalıştırmadaki bütün token'lar ve
sunucular aynı anahtarı kullanıyor. .NET 10, ASP.NET Core 10.0.16, JwtBearer 10.0.13 ve Microsoft.IdentityModel 8.19.2
üzerinde laboratuvar 20 kez çalıştırıldı ve 20'sinde de aynı yedi sayıyı verdi.
