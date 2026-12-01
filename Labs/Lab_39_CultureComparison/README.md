# Lab_39 — Kültüre Duyarlı Karşılaştırma

İlgili yazı: [#39 — Kültüre Duyarlı Karşılaştırma](https://blog.furkantural.com/Home/Post/39)

## İddia

On rol adı (`Admin`, `Editor`, `Author`, `Viewer`, `Moderator`, `Billing`, `Support`, `Auditor`, `Owner`,
`Guest`) kodda büyük harfle duran karşılıklarıyla (`ADMIN`, `EDITOR`…) eşleştiriliyor. Beşinde küçük
`i` var. Değişen şey karşılaştırmanın yolu ve o an geçerli kültür. Ölçülen şey, on rolden **kaçının
tanındığı**.

Büyük/küçük harf çevirisi ve büyük/küçük harfi yok sayan karşılaştırma, aksi söylenmedikçe o anki
kültürün kuralıyla yapılır. Türkçede `i`'nin büyüğü `İ`, `I`'nın küçüğü `ı`'dır. Kültür tr-TR
olduğunda tam olarak `i` taşıyan roller tanınmaz.

## Kanıt

```text
Senaryo                                                            Tanınan  Beklenen      Süre     Bellek  Sonuç
─────────────────────────────────────────────────────────────────  ───────  ─────────  ───────  ─────────  ─────
1) İstek, Accept-Language: en-US, ToUpper()                             10  = 10        127 ms     477 KB  GEÇTİ
2) İstek, Accept-Language: tr-TR, ToUpper()                              5  = 5           4 ms      52 KB  GEÇTİ
3) tr-TR, Equals + CurrentCultureIgnoreCase                              5  = 5           0 ms       2 KB  GEÇTİ
4) tr-TR, Equals + OrdinalIgnoreCase                                    10  = 10          0 ms       2 KB  GEÇTİ
5) Sözlük tr-TR'de kuruldu, arama en-US'te                               5  = 5           1 ms       2 KB  GEÇTİ
6) tr-TR, Regex IgnoreCase                                               5  = 5           2 ms      26 KB  GEÇTİ
7) tr-TR, Regex IgnoreCase + CultureInvariant                           10  = 10          0 ms      14 KB  GEÇTİ
8) tr-TR'de ToUpper() ile saklandı ve arandı                            10  = 10          0 ms       3 KB  GEÇTİ
9) tr-TR'de ToUpper() ile saklandı, ToUpperInvariant() ile arandı        5  = 5           0 ms       2 KB  GEÇTİ
```

Okuma notları:

- **1, başlangıç noktası.** Uç, gelen rolü `ToUpper()` ile büyütüp kodda duran kümede arıyor. İstek
  `Accept-Language: en-US` taşıyor, `UseRequestLocalization` kültürü en-US yapıyor. On rolün onu da
  tanındı. Geliştirici makinesinde görülen budur.
- **2, yalnızca başlık değişti.** Aynı uç, aynı veri, aynı süreç. İstek `Accept-Language: tr-TR`
  taşıyınca ara katman kültürü tr-TR yaptı ve `"Admin".ToUpper()` `"ADMİN"` döndü. `i` taşıyan beş rol
  403 aldı; hata yok, uyarı yok, yalnızca yetkisiz bir kullanıcı var.
- **3, IgnoreCase kurtarmıyor.** `StringComparison.CurrentCultureIgnoreCase` büyük/küçük harfi
  kültürün kuralıyla yok sayar. Türkçede `i` ile `I` aynı harfin iki hâli değil, iki ayrı harftir;
  `Admin` ile `ADMIN` eşit sayılmadı.
- **4, doğrusu.** `StringComparison.OrdinalIgnoreCase` kültüre bakmaz. Kültür hâlâ tr-TR ve on rolün
  onu da tanındı.
- **5, kültür sözlükte dondu.** Sözlük tr-TR altında `StringComparer.CurrentCultureIgnoreCase` ile
  kuruldu, arama en-US altında yapıldı. Arama anında `"Admin"` ile `"ADMIN"` en-US'te eşit; laboratuvar
  bunu ayrıca denetliyor. Yine de beş rol bulunmadı: karşılaştırıcı kültürü kurulduğu anda almıştı.
- **6, Regex de kültüre bakıyor.** `RegexOptions.IgnoreCase` ile kurulan desen tr-TR kültürünü
  kurulurken aldı. Türkçe eşlemede desendeki `I` yalnızca `ı` ile eşdeğer; girdideki `i`'ye uymadı.
- **7, Regex'in doğrusu.** `RegexOptions.CultureInvariant` desene sabit kültürün eşlemesini verdi:
  `I` ile `i` eşdeğer, on rolün onu da tanındı.
- **8, tutarlı yanlış.** Adlar tr-TR altında `ToUpper()` ile saklandı ve aynı yolla arandı. Saklanan
  `ADMİN` yanlış ama yazan ve arayan aynı yanlışı yaptığı için on rolün onu da bulundu. Hata görünmüyor.
- **9, kod düzeldi, veri düzelmedi.** Aynı saklanmış adlar bu kez `ToUpperInvariant()` ile arandı.
  Aranan `ADMIN`, saklanan `ADMİN`; beş rol bulunamadı. Arama kodunu düzeltmek, eskiden yazılmış veriyi
  düzeltmez.

## Çalıştır

```powershell
dotnet run
```

Veritabanı gerekmez. Laboratuvar 1. ve 2. senaryolar için `127.0.0.1` üzerinde rastgele bir portta
gerçek bir Kestrel açar ve on isteği gerçek HTTP ile gönderir; diğer senaryolar süreç içinde çalışır.
Makinenin kendi kültürü sonucu değiştirmez: her senaryo kültürünü kendisi kurar ve bitince eskisini
geri koyar. Yalnızca `InvariantGlobalization` açık bir ortamda çalışmaz, çünkü orada tr-TR kültürü
kurulamaz.

## Neden bu sayılar sabit

**Kültür her senaryoda açıkça kurulur.** Süreç içi senaryolar `CultureInfo.CurrentCulture`'ı kendisi
ayarlar ve geri alır; HTTP senaryolarında kültürü isteğin `Accept-Language` başlığı belirler,
varsayılan en-US'tir. Sayılan şey tanınan rol adedidir; zamanlamaya bağlı değildir.

Beklentiler ölçümden değil .NET 10 kaynağından geliyor ve koda gömülü: on rolün hepsi ya da `i`
taşımayanların sayısı.

- en-US'te büyük harf çevirisi ve büyük/küçük harfi yok sayan karşılaştırma ASCII için sabit kültürle
  aynıdır → 10
- tr ve az kültürlerinde `ToUpper()` Türkçe çevirme yolunu kullanır: `i` (U+0069) `İ` (U+0130) olur
  → `i` taşımayan 5 rol
- `CurrentCultureIgnoreCase`, ICU harmanlamasını ikincil güçte çalıştırır. Türkçe harmanlamada `ı`
  ile `i` ayrı birincil harflerdir, `I` `ı`'nın, `İ` `i`'nin büyüğüdür; `i` ile `I` birincil düzeyde
  ayrışır → 5
- `OrdinalIgnoreCase` kültür kullanmaz → 10
- `StringComparer.CurrentCultureIgnoreCase` her erişimde o anki kültürü yakalayan yeni bir
  karşılaştırıcı döndürür; sözlük onu kurulduğu anda alır → 5
- Regex kültürü desen kurulurken alır. tr ve az için `I` ↔ `ı`, `i` ↔ `İ` eşlemesini, sabit kültür için
  `I` ↔ `i` eşlemesini kullanır → 5 ve 10
- aynı kültürde aynı çevirme her iki tarafta aynı metni üretir → 10; `ToUpperInvariant()` ASCII'yi
  sabit kültürle çevirir ve Türkçe çevrilmiş saklı adla eşleşmez → 5

Kurulumun gerçekten kurulduğu ayrıca denetlenir ve kurulmadıysa laboratuvar fırlatır. İki rol
listesi ASCII olmalı, sıra sıra aynı adı taşımalı ve girdilerde büyük `I` bulunmamalı. Her senaryoda
kurulan kültürün adı istenen ad olmalı. HTTP senaryolarında her yanıt yalnızca 200 ya da 403 olmalı
ve ucun gördüğü kültür, istenen kültür olmalı. 5'te arama anındaki kültür `"Admin"` ile `"ADMIN"`'i
eşit saymalı. 8 ve 9'da on adın onu da ayrı ayrı saklanmış olmalı. Bütün senaryolarda `i` taşımayan
bir rol tanınmazsa karşılaştırma başka bir yerden bozuluyor demektir; laboratuvar o durumda da
fırlatır.

Süre ve bellek sütunları denetlenmez ve yazıda kullanılmaz. Laboratuvar üst üste altı kez
koşturuldu ve altısında da aynı sayıları verdi.
