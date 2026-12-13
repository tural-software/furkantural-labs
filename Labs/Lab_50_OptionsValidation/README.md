# Lab_50 — Seçenek Doğrulaması: Ayardaki Hata, Uygulama Başladıktan Sonra 10 İsteğin Kaçına Ulaştı

İlgili yazı: [#50 — Seçenek Doğrulaması](https://blog.furkantural.com/Home/Post/50)

Bu yazının iki laboratuvarı var. İkisi de bir ayar hatasının ulaştığı isteği sayıyor ama hatanın geldiği anı
ayırıyor:

| Laboratuvar | Soru |
|---|---|
| **Lab_50_OptionsValidation** (bu) | Hata uygulama açılırken ayarda duruyorsa, uygulama başladıktan sonra 10 isteğin kaçına ulaşıyor |
| [Lab_50_OptionsReload](../Lab_50_OptionsReload) | Uygulama geçerli ayarla başladıktan sonra hatalı değer yeniden yüklemeyle gelirse 10 isteğin kaçına ulaşıyor |

## İddia

Her senaryo aynı süreçte, `127.0.0.1:0` üzerinde bir minimal host kuruyor. Ayar kaynağı yalnızca bellekteki bir
sözlük; doğru hâli şu:

```text
Api:TabanAdres          = https://api.ornek.test
Api:ZamanAsimiSaniye    = 30
Api:YenidenDeneme:Adet  = 3
```

Her senaryo bu sözlüğe tek bir hata koyuyor: bir anahtar adı yanlış yazılıyor, bir değer boş bırakılıyor ya da iç içe
bir değer aralık dışına çıkıyor. Ayar sınıfında `[Required, Url]`, `[Range(1, 60)]` ve iç içe nesnede `[Range(0, 5)]`
var. Uygulama başlarsa `/ayar` ucuna 10 istek gidiyor; uç, senaryonun ilgilendiği ayar değerini düz metin olarak
döndürüyor.

Ölçülen birim "İstek": hatanın ulaştığı istek, yani yanıtı 500 olan ya da doğru ayarın vereceği değeri döndürmeyen.
Uygulama açılırken durursa istek gönderilmiyor ve sayı 0.

## Kanıt

```text
Senaryo                                                             İstek  Beklenen      Süre     Bellek  Sonuç
─────────────────────────────────────────────────────────────────  ──────  ─────────  ───────  ─────────  ─────
1) Configure<T> — anahtar adı yanlış yazılmış                          10  = 10        167 ms     1,3 MB  GEÇTİ
2) Configuration[...] ?? throw — değer boş dize                        10  = 10         18 ms     827 KB  GEÇTİ
3) Configuration[...] ?? varsayılan — anahtar adı yanlış yazılmış      10  = 10          7 ms     729 KB  GEÇTİ
4) ValidateDataAnnotations — ValidateOnStart yok                       10  = 10         11 ms    1015 KB  GEÇTİ
5) ValidateDataAnnotations + ValidateOnStart                            0  = 0           1 ms     392 KB  GEÇTİ
6) ValidateOnStart — iç içe değer aralık dışında                       10  = 10          6 ms     723 KB  GEÇTİ
7) ValidateOnStart + [ValidateObjectMembers]                            0  = 0           2 ms     421 KB  GEÇTİ
8) [OptionsValidator] kaynak üreteci + ValidateOnStart                  0  = 0           3 ms     406 KB  GEÇTİ
9) ValidateOnStart — aralık içi bir alanın anahtar adı yanlış          10  = 10          6 ms     715 KB  GEÇTİ
10) ValidateOnStart + ErrorOnUnknownConfiguration                       0  = 0           1 ms     387 KB  GEÇTİ
```

Sayının yanında laboratuvar her senaryoda hatanın nasıl ulaştığını da denetliyor; tutmazsa senaryo istisnayla düşüyor. Uygulama, istekte yakalanan istisnanın tür adını 500 yanıtının gövdesine yazıyor:

| Senaryo | Uygulama | Hatanın ulaştığı isteklerin yanıtı |
|---|---|---|
| 1 | başladı | 200, boş dize |
| 2 | başladı | 200, boş dize |
| 3 | başladı | 200, `https://localhost:7000` |
| 4 | başladı | 500, gövdede `OptionsValidationException` |
| 5, 7, 8 | `StartAsync` `OptionsValidationException` ile durdu | istek yok |
| 6 | başladı | 200, `99` |
| 9 | başladı | 200, `10` |
| 10 | `StartAsync` `InvalidOperationException` ile durdu | istek yok |

## Okuma notları

- **1–3, doğrulama yok.** `Configure<T>` yanlış yazılmış anahtarı görmezden geliyor ve özellik başlatıcısındaki boş dize
  kalıyor. `?? throw` yalnızca `null`'ı yakalıyor: anahtar var ama değeri boşsa kontrol geçiyor. `?? varsayılan` ise
  anahtar bulunamayınca geliştirme adresini koyuyor. Üçünde de uygulama sorunsuz açılıyor ve 10 isteğin 10'u yanlış
  değeri alıyor.
- **4, doğrulama var ama başlangıçta değil.** Doğrulama değer ilk okunduğunda çalışıyor. Uygulama açılıyor, değeri
  okuyan her istek `OptionsValidationException` ile 500 alıyor: 10 isteğin 10'u. Başarısız kurulum ilk istekten sonra
  da düzelmiyor.
- **5, `ValidateOnStart`.** Aynı hata uygulama açılırken yakalanıyor: `StartAsync` istisnayla dönüyor ve hiçbir istek
  karşılanmıyor.
- **6–8, iç içe nesne.** `ValidateDataAnnotations` yalnızca ayar sınıfının kendi özelliklerine bakıyor; `YenidenDeneme`
  nesnesindeki `[Range(0, 5)]` okunmuyor ve 99 geçiyor. Özelliğe `[ValidateObjectMembers]` eklenince doğrulama iç içe
  nesneye iniyor. 8. senaryo `ValidateDataAnnotations` çağırmıyor; tek doğrulayıcı `[OptionsValidator]` kaynak
  üretecinin yazdığı sınıf ve o da iç içe hatayı yakalıyor.
- **9–10, varsayılanı geçerli olan alan.** `ZamanAsimiSaniyesi` diye yazılan 30 hiçbir özelliğe bağlanmıyor; özellik
  başlatıcısındaki 10 `[Range(1, 60)]` içinde olduğu için doğrulama geçiyor. Doğrulama değerin geçerli olup olmadığına
  bakıyor, yazılan değerin bağlanıp bağlanmadığına değil. `BinderOptions.ErrorOnUnknownConfiguration` bağlayıcının
  karşılığı olmayan anahtarı reddetmesini sağlıyor; `ValidateOnStart` değeri açılışta kurdurduğu için hata da
  açılışta çıkıyor. Bu hata bir `OptionsValidationException` değil, bağlayıcının `InvalidOperationException`'ı.

## Çalıştır

```powershell
dotnet run --project Labs/Lab_50_OptionsValidation
```

Veritabanı gerekmez. Her senaryo kendi host'unu boş bir porta kurar ve kapatır.

## Neden bu sayılar sabit

Ayar kaynağı yalnızca bellekteki sözlük; `appsettings.json`, ortam değişkenleri ve komut satırı kaynakları senaryo
başında temizleniyor. İstekler sırayla gidiyor ve her yanıt aynı ayar değerinden üretiliyor; zamanlayıcı, ağ ya da
paralellik sonucu etkilemiyor. Laboratuvar 20 kez çalıştırıldı ve 20'sinde de aynı on sayıyı verdi.
