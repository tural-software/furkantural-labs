# Lab_34 — Sorgu Önbelleği

İlgili yazı: [#34 — Sorgu Önbelleği](https://blog.furkantural.com/Home/Post/34)

## İddia

Her senaryoda **aynı soru 1.000 kez** soruluyor: `Blogs` tablosundan Id'si verilen satır.
Değişen tek şey değerin sorguya **nasıl girdiği**: lambdanın yakaladığı bir değişken, elle
kurulmuş bir ifade ağacına gömülmüş bir sabit, SQL metnine yapıştırılmış bir sayı. Ölçülen
şey **EF Core'un sorguyu kaç kez derlediği**.

EF bir LINQ sorgusunu her çalıştırışta SQL'e baştan çevirmez. Ağacı bir anahtara dönüştürür,
o anahtarla derlenmiş sorgu önbelleğine bakar ve bulursa hazır planı kullanır. Soru, aynı
sorgunun iki çalıştırmasının ne zaman **aynı anahtarı** ürettiği.

## Kanıt

```text
Senaryo                                                              Derleme  Beklenen      Süre     Bellek  Sonuç
───────────────────────────────────────────────────────────────────  ───────  ─────────  ───────  ─────────  ─────
1) Lambda içinde yerel değişken, 1.000 farklı Id                           1  = 1         529 ms    84,6 MB  GEÇTİ
2) Elle kurulan ifade, Expression.Constant, 1.000 farklı Id            1.000  = 1000     3326 ms   254,8 MB  GEÇTİ
3) Aynı ifade, 1.000 istek ama 10 farklı Id                               10  = 10        465 ms    84,2 MB  GEÇTİ
4) Elle kurulan ifade, değer bir nesnenin alanında, 1.000 farklı Id        1  = 1         456 ms    84,3 MB  GEÇTİ
5) EF.Constant, 1.000 farklı Id                                            1  = 1         502 ms    92,1 MB  GEÇTİ
6) FromSqlRaw, Id metnin içinde, 1.000 farklı Id                       1.000  = 1000     3237 ms   249,7 MB  GEÇTİ
7) FromSql, Id parametre, 1.000 farklı Id                                  1  = 1         310 ms    88,7 MB  GEÇTİ
8) EF.CompileAsyncQuery, 1.000 farklı Id                                   1  = 1         268 ms    76,9 MB  GEÇTİ
```

Okuma notları:

- **1, sıfır noktası.** `Where(b => b.Id == id)`. Derleyici `id`'yi bir kapanış nesnesinin
  alanına koyar; EF o alana erişimi görür ve parametreye çevirir. Önbellek anahtarındaki ağaç
  her istekte aynıdır: ilk istek derler, kalan 999'u hazır planı kullanır.
- **2, tablonun sebebi.** Aynı filtre, bu kez `Expression.Parameter`, `Expression.Property`,
  `Expression.Constant(id)` ile elle kuruldu: dinamik filtre kurucularının yaptığı şey. EF
  lambda içindeki bir sabiti parametreye çevirmez, önbellek anahtarı da sabitleri
  **değeriyle** karşılaştırır. Her Id yeni bir anahtar, her istek yeni bir derleme.
- **3, önbellek bozuk değil.** Aynı kurucu, 1.000 istek, ama değerler 10 Id arasında
  dönüyor: 10 derleme. Kalan 990 istek önbellekten döndü. Bedeli sabitin varlığı değil,
  **aldığı farklı değer sayısı** belirler: durum ya da tür gibi birkaç değerli bir alan
  zararsızdır, Id, tarih ya da arama metni değildir.
- **4, kurucunun düzeltmesi.** 2'nin kurucusu, tek fark değerin bir nesneye konup alanından
  okunması: `Expression.Field(Expression.Constant(kutu), "Deger")`. EF değerlendirilebilen
  her üye erişimini yakalanmış değişken sayar ve parametreye çevirir. Derleyicinin lambdada
  kendiliğinden yaptığı şeyin elle yapılmış hâli; sonuç 1.
- **5, SQL'e sabit gömmek derlemeyi tekrarlatmaz.** `EF.Constant(id)` değeri SQL metnine
  sabit olarak yazdı ve veritabanına 1.000 farklı metin gitti. Derleme yine 1: `EF.Constant`
  önbellek anahtarında parametre olarak kalır, sabite çevrilmesi derlemeden **sonra**, SQL
  metni üretilirken yapılır. "Sorguda sabit istiyorum" ihtiyacının önbelleği kirletmeyen yolu
  budur; `Expression.Constant` değildir.
- **6, aynı hata SQL tarafında.** `FromSqlRaw("... WHERE [Id] = " + id)`. SQL metni sorgu
  kökünün bir parçasıdır ve önbellek anahtarına metin olarak girer: her Id yeni bir metin,
  her metin yeni bir derleme. Değerin kaçışsız biçimde SQL'e yazılması da cabası; derleyici
  bu satır için EF1003 uyarısını verir.
- **7, 6'nın düzeltmesi.** Aynı sorgu `FromSql($"... WHERE [Id] = {id}")` ile. Metin yer
  tutucusuyla sabit kalır, değer parametreye dönüşür: tek metin, tek derleme.
- **8, derlenmiş sorgu bir çare değil, bir kısayol.** `EF.CompileAsyncQuery` ile de 1. Bu,
  1. senaryonun sayısının aynısı: önbelleği zaten kirletmeyen bir sorgunun derleme sayısını
  düşürmez, düşürebileceği bir şey yoktur. Kazancı başka yerdedir: her çağrıda ağacı kurup
  önbellek anahtarını hesaplamaz.

## Çalıştır

```powershell
dotnet run
```

Veritabanı gerekir (bkz. depo kökündeki README, Kurulum). Tohum verisinin ilk 1.000 blogu
kullanılır; veri değiştirilmez.

## Neden bu sayılar sabit

**Her senaryo boş bir önbellekle başlar.** EF derlenmiş sorguları uygulama genelindeki bir
`IMemoryCache`'te tutar; aynı süreçteki senaryolar aynı önbelleği paylaşsaydı 4. senaryo 1.
senaryonun derlediği ağacı bulur ve 0 ölçerdi. Bu yüzden her senaryo `UseMemoryCache` ile
kendi boş `MemoryCache`'ini alır. Önbellek sınırsızdır, yani ölçüm sırasında hiçbir girdi
atılmaz.

**Her istek kendi context'ini açar.** Gerçek bir uygulamada her HTTP isteği yeni bir
`DbContext` alır; önbellek context'te değil, context'lerin paylaştığı iç servis
sağlayıcıdadır. Laboratuvar da her istekte yeni bir context açıyor, yani sayılan derlemeler
context ömrüne değil uygulamanın ömrüne ait.

**Derleme bir interceptor ile sayılır.** `IQueryExpressionInterceptor.QueryCompilationStarting`,
EF'in derleme hattının başında çağrılır ve önbellekte bulunan bir sorgu bu hatta hiç girmez.
Log satırı ayrıştırılmaz.

Beklentiler ölçümden değil EF Core 10 kaynağından geliyor ve koda gömülü:

- önbellek anahtarı ifade ağacının kendisidir ve sabitleri değeriyle karşılaştırır
  (`CompiledQueryCacheKeyGenerator`, `ExpressionEqualityComparer`)
- derleyicinin ürettiği kapanış nesnesi üzerinden okunan değer parametreye çevrilir → 1
- lambda içindeki bir `ConstantExpression`, kapanış tipi değilse sabit kalır
  (`ExpressionTreeFuncletizer.VisitConstant`) → 1.000
- aynı sabit aynı anahtarı üretir → 10 değer, 10
- değerlendirilebilen her üye erişimi yakalanmış değişken sayılır (`VisitMember`) → 1
- `EF.Constant` bu aşamada bilerek parametre yapılır, sabite çevrilmesi sonradır → 1
- `FromSqlQueryRootExpression` eşitliğinde SQL metni karşılaştırılır → 1.000
- `FromSql`'in argümanları sorgu kökünde parametreye çevrilir → 1
- derlenmiş sorgu ilk çağrıda bir kez derlenir ve önbelleğe bakmaz (`CompiledQueryBase`) → 1

Kurulumun gerçekten kurulduğu her senaryoda ayrıca denetlenir ve kurulmadıysa senaryo
fırlatır: 1.000 isteğin her biri istediği Id'nin satırını aldı, 1.000 istek için tam 1.000
komut veritabanına gitti, veritabanına giden **farklı SQL metni** sayısı beklenene eşit
(1, 4, 7 ve 8'de 1; 3'te 10; 2, 5 ve 6'da 1.000). Bu son denetim 5. senaryonun asıl
kanıtıdır: 1.000 farklı metin gitti, ama sorgu bir kez derlendi. Derleme sayısı ile SQL
metni sayısı aynı şey değildir.

Süre ve bellek sütunları denetlenmez ve yazıda kullanılmaz; makineye ve veritabanının
nerede durduğuna göre değişir. Denetlenen tek sayı derleme adedidir. Laboratuvar üst üste
altı kez koşturuldu ve altısında da aynı sayıları verdi.
