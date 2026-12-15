# Lab_57 — JWT İptali: Çıkıştan Sonra Giden 10 İsteğin Kaçı 200 Aldı

İlgili yazı: [#57 — JWT Ömrü](https://blog.furkantural.com/Home/Post/57)

Bu yazının iki laboratuvarı var. İkisi de bir JWT'nin üzerinde yazan süreden ne kadar farklı yaşadığına bakıyor ama
farklı şeyi sayıyor:

| Laboratuvar | Soru |
|---|---|
| [Lab_57_JwtClockSkew](../Lab_57_JwtClockSkew) | Süresi dolmuş ya da henüz başlamamış 10 token'ın kaçı JwtBearer'dan 200 alıyor |
| **Lab_57_JwtRevocation** (bu) | Çıkıştan sonra giden 10 isteğin kaçı 200 alıyor |

## İddia

Her senaryo aynı süreçte bir ya da iki Kestrel kuruyor; ikisi de `AddJwtBearer` ile kimlik doğruluyor. Token 15
dakikalık ve kullanıcının o anki güvenlik damgasını (`stamp`) taşıyor. Damgalar bellekteki bir depoda duruyor; iki
sunucu aynı depoyu paylaşıyor, `IMemoryCache`'leri ayrı.

Senaryonun akışı:

1. Kullanıcı giriş yapıyor ve eski token'ı alıyor.
2. Eski token'la her sunucuya bir istek gidiyor; 200 almazsa laboratuvar istisnayla düşüyor. Bu istek önbelleği de
   dolduruyor.
3. Birinci sunucuda `POST /cikis`: depodaki damga yenileniyor.
4. 10 istek gidiyor: ya eski token'la ya da çıkıştan sonra verilen yeni token'la; ikinci sunucu varsa ona.

Denetim türleri:

| Denetim | `OnTokenValidated` |
|---|---|
| Yalnızca imza ve süre | Yok |
| Damga her istekte depodan | Token'daki damgayı depodakiyle karşılaştırıyor |
| Damga 1 dk önbellekte | Aynı karşılaştırma, depodaki damga `IMemoryCache`'te 1 dakika tutuluyor |
| Önbellek, çıkışta siliniyor | Aynısı; ayrıca `/cikis` önbellek kaydını siliyor |

Ölçülen birim "Kabul edilen": 200 alan istek. Çıkış token'ı her sunucuda geçersiz kılsaydı eski token'la 0, yeni token'la 10
olurdu.

## Kanıt

```text
Senaryo                                                                Kabul edilen  Beklenen      Süre     Bellek  Sonuç
─────────────────────────────────────────────────────────────────────  ────────────  ─────────  ───────  ─────────  ─────
1) Yalnızca imza ve süre — eski token                                            10  = 10        403 ms     2,0 MB  GEÇTİ
2) Damga her istekte depodan — eski token                                         0  = 0          52 ms     1,5 MB  GEÇTİ
3) Damga her istekte depodan — yeni girişin token'ı                              10  = 10         24 ms     1,2 MB  GEÇTİ
4) Damga her istekte depodan — eski token, ikinci sunucu                          0  = 0          60 ms     2,2 MB  GEÇTİ
5) Damga 1 dk önbellekte — eski token                                            10  = 10         23 ms     1,2 MB  GEÇTİ
6) Damga 1 dk önbellekte — yeni girişin token'ı                                   0  = 0          24 ms     1,2 MB  GEÇTİ
7) Önbellek, çıkışta siliniyor — eski token                                       0  = 0          21 ms     1,2 MB  GEÇTİ
8) Önbellek, çıkışta siliniyor — yeni girişin token'ı                            10  = 10         22 ms     1,2 MB  GEÇTİ
9) Önbellek, çıkışta siliniyor — eski token, ikinci sunucu                       10  = 10         43 ms     2,2 MB  GEÇTİ
10) Damga her istekte depodan — yeni girişin token'ı, ikinci sunucu              10  = 10         47 ms     2,3 MB  GEÇTİ
11) Önbellek, çıkışta siliniyor — yeni girişin token'ı, ikinci sunucu             0  = 0          36 ms     2,2 MB  GEÇTİ
```

Reddedilen her istekte 401'in `WWW-Authenticate` başlığı `invalid_token` taşımıyorsa süreç istisnayla düşüyor. Çıkış
isteği 204 almazsa da düşüyor.

## Okuma notları

- **Çıkış sunucudaki durumu değiştirir, token'ı değiştirmez.** Yalnızca imza ve süre denetlendiğinde eski token'ın 10
  isteğinin 10'u geçti (1). Token kendi içinde geçerli; onu geçersiz kılacak olan, doğrulamanın sunucudaki bir
  duruma bakmasıdır.
- **Damgayı her istekte okumak eski token'ı hemen düşürüyor.** `OnTokenValidated` karşılaştırması imzası ve süresi
  geçerli token'ı reddetti (2), yeni girişi geçirdi (3). Depo ortak olduğu için çıkışı görmeyen ikinci sunucu da eski
  token'ı reddetti (4) ve yeni girişi geçirdi (10).
- **Damgayı önbelleğe almak iki yönde bozuyor.** Önbellekte çıkıştan önceki damga dururken eski token 10'da 10 geçti
  (5) ve aynı kayıt yüzünden yeni girişin token'ı 10'da 0 kaldı (6). Kayıt düşene kadar çıkış yapan token içeride
  kalıyor, yeniden giriş yapan kullanıcı dışarıda.
- **Çıkışta silmek yalnızca o sunucunun önbelleğine ulaşıyor.** Tek sunucuda sorun kapandı (7, 8). Aynı ayarla ikinci
  sunucuya giden eski token 10'da 10 geçti (9), yeni girişin token'ı 10'da 0 kaldı (11). İki sunucu aynı süreçte
  çalışıyor ama her birinin servis kabında ayrı bir `IMemoryCache` örneği var; `Remove` yalnızca çıkışı işleyen
  sunucunun kaydını sildi. Depo ise iki sunucuya aynı nesne olarak verildiği için 4. ve 10. senaryoda böyle bir ayrım
  oluşmadı. Üretimde ikinci sunucu ayrı bir süreçtir ve kayıtlar orada da ayrıdır.

## Çalıştır

```powershell
dotnet run --project Labs/Lab_57_JwtRevocation
```

Veritabanı gerekmez. Her senaryo kendi Kestrel'ini (ya da ikisini) `127.0.0.1` üzerinde boş portlara kurar ve kapatır.

## Neden bu sayılar sabit

Token'lar 15 dakikalık ve senaryo 1 saniyeden kısa sürüyor; süre hiçbir senaryoda sonucu etkilemiyor. Önbellek
kaydının 1 dakikalık süresi senaryo içinde hiç dolmuyor. İstekler sırayla gidiyor, aynı anda iki istek yok. Her
senaryo yeni bir depo ve yeni sunucular kuruyor, dolayısıyla önceki senaryonun önbelleği taşınmıyor. Damgalar her
çalıştırmada rastgele üretiliyor ama karşılaştırma yalnızca eşitliğe bakıyor. .NET 10, ASP.NET Core 10.0.16,
JwtBearer 10.0.13 ve Microsoft.IdentityModel 8.19.2 üzerinde laboratuvar 20 kez çalıştırıldı ve 20'sinde de aynı on bir
sayıyı verdi.
