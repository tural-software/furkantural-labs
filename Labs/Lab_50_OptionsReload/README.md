# Lab_50 — Seçenek Doğrulaması: Başladıktan Sonra Yüklenen Hatalı Değer 10 İsteğin Kaçına Ulaştı

İlgili yazı: [#50 — Seçenek Doğrulaması](https://blog.furkantural.com/Home/Post/50)

Bu yazının iki laboratuvarı var. İkisi de bir ayar hatasının ulaştığı isteği sayıyor ama hatanın geldiği anı
ayırıyor:

| Laboratuvar | Soru |
|---|---|
| [Lab_50_OptionsValidation](../Lab_50_OptionsValidation) | Hata uygulama açılırken ayarda duruyorsa, uygulama başladıktan sonra 10 isteğin kaçına ulaşıyor |
| **Lab_50_OptionsReload** (bu) | Uygulama geçerli ayarla başladıktan sonra hatalı değer yeniden yüklemeyle gelirse 10 isteğin kaçına ulaşıyor |

## İddia

Her senaryo aynı süreçte, `127.0.0.1:0` üzerinde bir minimal host kuruyor. Ayar kaynağı laboratuvarın kendi
`ConfigurationProvider`'ı; başlangıçta `Api:TabanAdres = https://api.ornek.test`. Ayar sınıfında `[Required, Url]` var
ve kayıt, 1–4. ve 6. senaryolarda `ValidateDataAnnotations().ValidateOnStart()` ile bitiyor. Uygulama bu geçerli
değerle açılıyor.

Sonra sağlayıcı `TabanAdres`'i boş dizeyle değiştirip `OnReload()` çağırıyor; bir dosya sağlayıcısının dosya
değişince yaptığı bildirim bu. Ardından `/ayar` ucuna 10 istek gidiyor; uç `TabanAdres`'i senaryonun seçtiği arayüzden
okuyup düz metin olarak döndürüyor.

Ölçülen birim "İstek": hatalı değerin ulaştığı istek, yani yanıtı 500 olan ya da boş adres döndüren.

## Kanıt

```text
Senaryo                                                    İstek  Beklenen      Süre     Bellek  Sonuç
────────────────────────────────────────────────────────  ──────  ─────────  ───────  ─────────  ─────
1) IOptions<T> — değer yüklemeden önce okunmuş                 0  = 0         184 ms     1,3 MB  GEÇTİ
2) IOptions<T> — değer ilk kez yüklemeden sonra okunuyor      10  = 10         19 ms     903 KB  GEÇTİ
3) IOptionsSnapshot<T>                                        10  = 10         10 ms     924 KB  GEÇTİ
4) IOptionsMonitor<T>.CurrentValue                            10  = 10          7 ms     698 KB  GEÇTİ
5) IOptionsMonitor<T>.CurrentValue — doğrulama yok            10  = 10          7 ms     674 KB  GEÇTİ
6) IOptionsMonitor<T>.OnChange — son geçerli değeri tut        0  = 0           8 ms     692 KB  GEÇTİ
```

Sayının yanında laboratuvar her senaryoda şunları da denetliyor; tutmazsa senaryo istisnayla düşüyor. Uygulama, istekte yakalanan istisnanın tür adını 500 yanıtının gövdesine yazıyor:

| Senaryo | Yüklemeden önce bir istek okudu mu | `OnReload()` çağrısı | Hatalı değerin ulaştığı isteklerin yanıtı |
|---|---|---|---|
| 1 | evet, doğru adres | `OptionsValidationException` taşıyan istisna fırlattı | — |
| 2 | hayır | `OptionsValidationException` taşıyan istisna fırlattı | 500, gövdede `OptionsValidationException` |
| 3 | evet, doğru adres | `OptionsValidationException` taşıyan istisna fırlattı | 500, gövdede `OptionsValidationException` |
| 4 | evet, doğru adres | `OptionsValidationException` taşıyan istisna fırlattı | 500, gövdede `OptionsValidationException` |
| 5 | evet, doğru adres | sessiz döndü | 200, boş dize |
| 6 | evet, doğru adres | `OptionsValidationException` taşıyan istisna fırlattı | — |

## Okuma notları

- **`ValidateOnStart` yalnızca açılışı korur.** Uygulama geçerli değerle açıldı; hatalı değer yüklemeyle geldiğinde
  1–4. senaryoların hiçbirinde uygulama durmadı. Doğrulama her yüklemede yeniden çalıştı ve sonucunu isteklere taşıdı.
- **`IOptions<T>` değeri ilk okunduğunda kurar, açılışta değil.** 1. senaryoda bir istek değeri yüklemeden önce okudu;
  o değer kaldı ve yükleme ona hiç ulaşmadı. 2. senaryoda yüklemeden önce kimse okumadı: `ValidateOnStart` açılışta
  değeri doğruladı ama `IOptions<T>`'nin kendi değeri ilk istekte, artık hatalı olan ayardan kuruldu ve 10 isteğin
  10'u 500 aldı. dotnet/runtime'ın ana dalında `ValidateOnStart`'ın doğruladığı değeri `IOptions<T>`'ye de yazan kod
  var; .NET 10'da bu davranış yok. Değişiklik bir sürüme girerse 2. senaryo kırmızı yanar.
- **`IOptionsSnapshot<T>` ve `IOptionsMonitor<T>`** değişikliği görmek için seçilen arayüzler; hatalı değişikliği de
  görüyorlar. İkisinde de değeri okuyan her istek `OptionsValidationException` ile 500 aldı. Doğrulama olmayan
  5. senaryoda yükleme sessiz geçti ve her istek boş adresi 200 ile aldı.
- **Yükleme çağrısı da hata fırlatıyor.** `ValidateOnStart`, açılışta değeri `IOptionsMonitor<T>` üzerinden
  doğruluyor; böylece izleyici değişiklik bildirimine abone oluyor ve uygulama yalnızca `IOptions<T>` okusa bile
  (1. senaryo) yükleme bildirimini çağıran kod `OptionsValidationException` taşıyan bir istisna alıyor. Burada çağıran
  laboratuvarın kendisi; bir dosya sağlayıcısında çağıran dosya izleyicisi olur. O yol ölçülmedi.
- **`OnChange` yalnızca geçerli değerle çağrılıyor.** 6. senaryodaki sınıf açılışta `CurrentValue`'yu alıyor ve
  `OnChange` ile gelen her değeri saklıyor. Hatalı yüklemede `OnChange` çağrılmadı, saklanan doğru adres kaldı ve
  hiçbir istek hatalı değeri görmedi.

## Çalıştır

```powershell
dotnet run --project Labs/Lab_50_OptionsReload
```

Veritabanı gerekmez. Her senaryo kendi host'unu boş bir porta kurar ve kapatır.

## Neden bu sayılar sabit

Yeniden yükleme bir dosya izleyicisinden değil, laboratuvarın `OnReload()` çağrısından geliyor; çağrı döndüğünde bütün
değişiklik dinleyicileri çalışmış oluyor, istekler ondan sonra ve sırayla gidiyor. Zamanlayıcı ya da paralellik sonucu
etkilemiyor. Laboratuvar 20 kez çalıştırıldı ve 20'sinde de aynı altı sayıyı verdi.
