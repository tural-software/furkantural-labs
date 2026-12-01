# Lab_36 — Model Doğrulama

İlgili yazı: [#36 — Model Doğrulama](https://blog.furkantural.com/Home/Post/36)

## İddia

Bir sipariş DTO'su var. Müşteri adı ve e-posta için `[Required]` ve `[EmailAddress]`, adres için
`[Required]` ve adresin içinde şehir için yine `[Required]`, kalemler için `[MinLength(1)]` ve
her kalemin adedi için `[Range(1, 100)]` yazılı. Teslim tarihinin sipariş tarihinden önce
olmamasını `IValidatableObject` denetliyor. **Beş sipariş** gönderiliyor, her birinde **tek bir
kusur** var:

1. müşteri adı yok,
2. e-posta biçimi bozuk,
3. adreste şehir yok,
4. ilk kalemin adedi 0,
5. teslim tarihi sipariş tarihinden önce.

Değişen şey siparişi kimin doğruladığı: hiç kimse, elle çağrılan `Validator.TryValidateObject`,
.NET 10'un `AddValidation` hattı, MVC'nin model doğrulaması. Ölçülen şey kusurlu siparişlerden
**kaçının 200 ile kabul edildiği**.

Öznitelikleri yazmak doğrulamayı kurmak değildir. Bir şeyin onları okuması gerekir ve okuyanların
hepsi aynı derinliğe inmez.

## Kanıt

```text
Senaryo                                                                        Kabul edilen kusurlu  Beklenen      Süre     Bellek  Sonuç
─────────────────────────────────────────────────────────────────────────────  ────────────────────  ─────────  ───────  ─────────  ─────
1) Minimal API, doğrulama yok                                                                     5  = 5          91 ms     720 KB  GEÇTİ
2) Minimal API, elle Validator.TryValidateObject, varsayılan aşırı yükleme                        3  = 3          17 ms     309 KB  GEÇTİ
3) Minimal API, elle Validator.TryValidateObject, validateAllProperties: true                     2  = 2           1 ms      66 KB  GEÇTİ
4) Aynı çağrı, DTO konumsal record                                                                4  = 4           2 ms      73 KB  GEÇTİ
5) Minimal API, .NET 10 AddValidation                                                             0  = 0          13 ms     313 KB  GEÇTİ
6) AddValidation, DTO konumsal record                                                             0  = 0           1 ms      85 KB  GEÇTİ
7) MVC denetleyici, [ApiController] yok                                                           5  = 5          18 ms     475 KB  GEÇTİ
8) MVC denetleyici, [ApiController]                                                               0  = 0           7 ms     300 KB  GEÇTİ
```

Okuma notları:

- **1, başlangıç noktası.** Minimal API gövdeyi nesneye çeviriyor ve işleyiciyi çağırıyor.
  Öznitelikler sınıfta duruyor, ama .NET 10'dan önce onları okuyan bir adım minimal API boru
  hattında yoktu; .NET 10'da da `AddValidation` çağrılmadıkça yok. Beşi de geçti.
- **2, ilk akla gelen elle düzeltme.** `Validator.TryValidateObject(nesne, baglam, sonuclar)`. Üç
  parametreli aşırı yükleme `validateAllProperties: false` geçiyor ve kök nesnenin özelliklerinde
  **yalnızca `[Required]`'a** bakıyor. Eksik müşteri reddedildi. Tarih de reddedildi: özelliklerde
  hata yoksa `IValidatableObject` her iki aşırı yüklemede de çalışıyor. Bozuk e-posta bu yüzden
  geçti. Şehirsiz adres ve 0 adetli kalem başka sebeple geçti: ikisi de iç içe ve Validator iç içe
  nesneye inmiyor; 3 bu iki sebebi ayırıyor.
- **3, dördüncü parametre.** `validateAllProperties: true` bozuk e-postayı da yakaladı. Kalan
  ikisi iç içe: `Adres` boş olmadığı için üzerindeki `[Required]` geçti, ama Validator `Adres`'in
  **içine** bakmadı; listenin elemanlarına da bakmadı.
- **4, aynı çağrı, record.** DTO konumsal bir record'a çevrildi:
  `record SiparisKaydi([Required] string? Musteri, ...)`. Hedef belirtilmeden konumsal parametreye
  yazılan öznitelik **parametrede** kalır, derleyicinin ürettiği özelliğe geçmez. Validator
  özelliklerin özniteliklerini okuduğu için hiçbirini görmedi. Yalnızca `IValidatableObject`
  çalıştı ve tarihi yakaladı.
- **5, .NET 10'un yerleşik hattı.** `builder.Services.AddValidation()`. Bir kaynak üreteci hangi
  türlerin ve üyelerin doğrulanacağını uçların parametre türlerinden derleme anında çıkarıyor;
  çalışma anında her minimal API ucuna bir filtre ekleniyor ve bu filtre iç içe nesnelere ve liste
  elemanlarına iniyor. Beşi de 400 aldı; hata anahtarları `Adres.Sehir` ve `Kalemler[0].Adet` gibi
  yolları taşıyor.
- **6, aynı hat, record.** Üretilen kod öznitelikleri çalışma anında yansımayla, hem özellikten
  hem de aynı adlı kurucu parametresinden okuyor. 4'teki sorun record'da değil, Validator'da.
- **7, MVC, `[ApiController]` yok.** MVC'nin model doğrulaması iç içe nesnelere ve listelere
  iniyor; beş isteğin beşinde de `ModelState.IsValid` `false` idi. Eylem buna bakmadığı ve
  çalışmasını durduran bir filtre olmadığı için beşi de işlendi.
- **8, `[ApiController]`.** Öznitelik `ModelStateInvalidFilter`'ı ekliyor: geçersiz `ModelState`
  eylem çalışmadan 400 ile dönüyor.

## Çalıştır

```powershell
dotnet run
```

Veritabanı gerekmez; laboratuvar üç ayrı uygulamayı rastgele portlarda ayağa kaldırır: doğrulamasız
minimal API, `AddValidation` ile minimal API ve MVC.

## Neden bu sayılar sabit

**Her kusurlu sipariş tek bir kusur taşır.** Her senaryo kusursuz bir siparişten başlar ve her
istekte yalnızca bir alanı bozar. Böylece bir isteğin kabul edilmesi, tam olarak o kusuru
yakalayan bir adımın olmadığı anlamına gelir. Sayılar zamanlamaya bağlı değildir; istekler
sırayla gönderilir ve ölçülen şey durum kodudur.

Beklentiler ölçümden değil .NET 10 kaynağından geliyor ve koda gömülü:

- minimal API, `AddValidation` çağrılmadıkça uçlara doğrulama filtresi eklemez
  (`RouteEndpointDataSource`: filtre yalnızca `ValidationOptions`'ta çözümleyici varsa eklenir) → 5
- `Validator.TryValidateObject` üç parametreyle çağrıldığında kök nesnenin özelliklerinde yalnızca
  `RequiredAttribute` değerlendirilir; iç içe nesnelere inilmez; özellik hatası yoksa tür
  öznitelikleri ve `IValidatableObject` çalışır → müşteri ve tarih yakalanır → 3
- `validateAllProperties: true` bir özelliğin bütün özniteliklerini değerlendirir ama değerini
  yalnızca o özniteliklere verir; `Validator` değerin kendi özelliklerine inmez → iç içe iki kusur
  geçer → 2
- konumsal record parametresine hedefsiz yazılan öznitelik özelliğe kopyalanmaz; `Validator`
  özelliklerin özniteliklerini okur → yalnızca `IValidatableObject` kalır → 4
- `AddValidation` ile eklenen filtre parametrenin türünü, üretecin çıkardığı tür bilgisiyle
  doğrular; özellik doğrulaması karmaşık değerlere ve sayılabilir değerlerin elemanlarına iner;
  üretilen `ValidationAttributeCache` bir üyenin özniteliklerini özellikten ve aynı adlı kurucu
  parametresinden toplar → 0 ve 0
- MVC'nin `ValidationVisitor`'ı karmaşık türlere ve koleksiyonlara iner, ama sonucu yalnızca
  `ModelState`'e yazar; `[ApiController]` olmadan eylemi durduran bir filtre yoktur → 5
- `[ApiController]` `ModelStateInvalidFilter`'ı ekler → 0

Kurulumun gerçekten kurulduğu her senaryoda ayrıca denetlenir ve kurulmadıysa senaryo fırlatır:
kusursuz siparişin 200 ile kabul edildiği (gövde doğru bağlanıyor), her 400 yanıtının hata
listesinde **yalnızca** o isteğin kusurlu alanının bulunduğu (ret başka bir sebepten gelmiyor),
işleyicinin tam kabul edilen istek sayısı kadar çalıştığı ve 7'de eylemin beş istekte de geçersiz
`ModelState` gördüğü (doğrulama gerçekten çalıştı).

Süre ve bellek sütunları denetlenmez ve yazıda kullanılmaz. 1. senaryo ilk isteklerin ısınma
maliyetini üstleniyor. Denetlenen tek sayı kabul edilen kusurlu sipariş adedidir. Laboratuvar üst
üste altı kez koşturuldu ve altısında da aynı sayıları verdi.
