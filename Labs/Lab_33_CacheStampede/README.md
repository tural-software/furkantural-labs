# Lab_33 — Cache Stampede

İlgili yazı: [#33 — Cache Stampede](https://blog.furkantural.com/Home/Post/33)

## İddia

Her senaryoda **pahalı bir kaynağın önünde bir cache** duruyor ve istekler kaynak henüz
cevap vermemişken geliyor. Değişen şey cache'in türü, anahtar sayısı ve kaynağın ya da
isteklerden birinin başına gelen. Ölçülen şey **kaynağın kaç kez çağrıldığı**: gerçek bir
uygulamada bu, aynı veritabanı sorgusunun kaç kez çalıştığıdır.

Cache doluyken hiçbir sorun yok. Sorun girdinin **boş olduğu anda**: ilk yayından sonra,
süre dolduğunda, bir yazma girdiyi düşürdüğünde. O pencerede gelen istekler ya tek bir işe
katılır ya da her biri işi baştan yapar.

## Kanıt

```text
Senaryo                                                                  Kaynak çağrısı  Beklenen      Süre     Bellek  Sonuç
───────────────────────────────────────────────────────────────────────  ──────────────  ─────────  ───────  ─────────  ─────
1) IMemoryCache.GetOrCreateAsync, 100 istek aynı anda                               100  = 100        17 ms      90 KB  GEÇTİ
2) IMemoryCache.GetOrCreateAsync, aynı 100 istek sırayla                              1  = 1           0 ms      13 KB  GEÇTİ
3) HybridCache.GetOrCreateAsync, 100 istek aynı anda                                  1  = 1          50 ms     111 KB  GEÇTİ
4) HybridCache, 10 anahtar × 10 istek aynı anda                                      10  = 10          3 ms      82 KB  GEÇTİ
5) HybridCache, kaynak hata veriyor, ardından tek istek                               2  = 2           4 ms      86 KB  GEÇTİ
6) HybridCache, kaynak hatayı yutup null döndürüyor, ardından tek istek               1  = 1           1 ms      52 KB  GEÇTİ
7) HybridCache, işi başlatan ilk istek iptal ediliyor                                 1  = 1           4 ms     126 KB  GEÇTİ
8) İki sunucu, ortak L2, 50 + 50 istek aynı anda                                      2  = 2           6 ms      89 KB  GEÇTİ
9) Üçüncü sunucu, L2 dolu, 50 istek aynı anda                                         0  = 0          21 ms      47 KB  GEÇTİ
```

Okuma notları:

- **1 ve 2, tablonun sebebi.** Aynı cache, aynı anahtar, aynı 100 istek. Tek fark
  isteklerin kaynak meşgulken üst üste binip binmediği: binince 100 çağrı, sırayla gelince
  1. `GetOrCreateAsync` bozuk değil, ama bir kilit de değil — okur, bulamazsa üretir, sonra
  yazar. Okuma ile yazma arasındaki pencerede gelen her istek girdiyi boş bulur ve kaynağı
  kendisi çağırır.
- **3, aynı kurgunun tek değişkenli karşılığı.** Yalnızca cache'in türü değişti ve 100
  çağrı 1'e indi. `HybridCache` aynı anahtar için süren bir iş varsa yeni istek onu
  başlatmaz, ona katılır ve aynı sonucu bekler.
- **4, birleştirme anahtar başına.** On anahtar, on çağrı. Kaynağın kapısı açılmadan onun
  da başlamış olması ayrıca denetleniyor: farklı anahtarlar birbirini beklemedi. Bütün
  cache'i tek bir kilide bağlayan elle yazılmış çözüm de on çağrı yapardı, ama on işi
  sıraya dizerdi.
- **5, hata paylaşılır ama saklanmaz.** İlk çağrı patladı ve bekleyen 100 isteğin 100'ü
  aynı hatayı aldı. Arkadan gelen tek istek kaynağı yeniden çağırdı ve değeri aldı; toplam
  2. Hata önbelleğe yazılsaydı ikinci çağrı hiç olmazdı ve bu anahtar süre dolana kadar
  hata döndürürdü.
- **6, 5'in tek değişkenli karşılığı: hatayı yutmak onu önbelleğe yazar.** Aynı kaynak,
  aynı ilk çağrıda aynı hata; tek fark fabrikanın hatayı yakalayıp `null` döndürmesi.
  `HybridCache` için bu başarılı bir sonuç: 100 isteğin 100'ü `null` aldı, `null` saklandı
  ve arkadan gelen istek kaynağa hiç gitmeden yine `null` aldı. Toplam 1. 5'teki 2'nin
  kaybolan çağrısı, geçici hatanın girdinin ömrü boyunca cevap olarak kalması demek.
- **7, bir isteğin iptali diğerlerini düşürmez.** İşi başlatan istek iptal edildi ve
  yalnızca kendisi `OperationCanceledException` aldı. Kaynağa giden iş ne durdu ne yeniden
  başladı; bekleyen 99 istek değeri aldı. Kaynağa verilen jeton, isteği ilk başlatanın
  jetonu değil, paylaşılan işin jetonudur ve ancak bekleyenlerin hepsi ayrıldığında iptal
  olur.
- **8, koruma süreç içidir.** İki sunucu da kendi 50 isteğini tek çağrıya indirdi, ama
  birbirlerinden habersiz: ikisi de L2'ye baktı, ikisi de boş buldu, ikisi de kaynağa gitti.
  Ortak bir dağıtık cache, dağıtık kilit değildir. N sunuculu bir kurulumda soğuk bir
  anahtarın bedeli en fazla N çağrıdır, 1 değil.
- **9, L2'nin asıl işi.** Kendi belleği boş üçüncü sunucu değeri L2'de buldu ve kaynağı hiç
  çağırmadı; 50 isteğin hepsi 8. senaryoda üretilen değeri aldı. L2 eşzamanlı ilk
  ıskalamayı önlemez, ondan **sonra** gelen sunucuların aynı bedeli ödemesini önler.

## Çalıştır

```powershell
dotnet run
```

Veritabanı ve ağ gerekmez. Kaynak bellek içindeki bir sınıftır, L2 süreç içinde paylaşılan
bir `MemoryDistributedCache`'tir, "sunucu" ise kendi `ServiceProvider`'ı ve dolayısıyla
kendi bellek içi cache'i olan ayrı bir `HybridCache` örneğidir.

## Neden bu sayılar sabit

Kaynak bir **kapının** arkasında bekliyor: çağrıldığında sayacı artırıyor, sonra kapı
açılana kadar cevap vermiyor. Laboratuvar bütün istekleri gönderiyor, **sonra** kapıyı
açıyor. Gerçek hayatta bir sorgunun sürdüğü pencereye denk gelen şey burada kapının kapalı
kaldığı süre; böylece "istekler kaynak meşgulken geldi" koşulu zamanlamaya
değil kurguya bağlı ve her makinede aynı.

Beklentiler ölçümden değil sözleşmeden geliyor ve koda gömülü:

- `IMemoryCache.GetOrCreateAsync` okuma, üretme ve yazmayı kilitsiz sırayla yapar → 100
- girdi oluştuktan sonra gelen istek onu bulur → 1
- `HybridCache` aynı anahtar için süren işe yeni istekleri katar → 1
- katılma anahtar başınadır → 10
- hata katılanların hepsine iletilir, önbelleğe yazılmaz → 2
- fabrikanın döndürdüğü `null` başarılı bir sonuçtur ve saklanır → 1
- paylaşılan işin jetonu yalnızca bütün bekleyenler ayrılınca iptal olur → 1
- birleştirme her `HybridCache` örneğinin kendi belleğindedir → 2
- L2'de bulunan değer kaynağa gidilmeden döner → 0

`HybridCache` için hata, iptal ve sunucu gerekçeleri `dotnet/extensions` deposundaki
varsayılan uygulamadan okundu: süren işler örneğe ait bir `ConcurrentDictionary`'de
tutulur, hata durumunda kayıt silinip istisna bekleyenlere iletilir, paylaşılan jeton son
bekleyen ayrıldığında iptal edilir ve hiçbir yerde süreçler arası kilit yoktur.

Kurulumun gerçekten kurulduğu her senaryoda ayrıca denetlenir ve kurulmadıysa senaryo
fırlatır: her senaryoda bütün isteklerin beklenen değeri aldığı, 4'te on çağrının da kapı
açılmadan başladığı, 5'te 100 isteğin 100'ünün hatayı aldığı ve arkadan gelen isteğin
değeri aldığı, 6'da 100 isteğin 100'ünün `null` aldığı, 7'de ilk isteğin gerçekten iptal
edildiği, 8'de iki sunucunun da kapı açılmadan L2'ye baktığı, 9'da üçüncü sunucunun L2'ye
tam bir kez baktığı ve 8'in değerini aldığı. Bu denetimler olmasa bir senaryo doğru sayıyı
yanlış sebeple verebilirdi: örneğin 8'de ikinci sunucu L2'ye birincinin yazmasından sonra
bakmış olsaydı ölçüm 1 çıkardı ve yanlışlıkla "ortak L2 korur" derdi.

L2 yazımı, değer bekleyen isteklere teslim edildikten **sonra** arka planda yapılır. Bu
yüzden 9. senaryo başlamadan önce değerin L2'ye gerçekten yazılmış olması bekleniyor; aksi
hâlde üçüncü sunucunun L2'yi boş bulması bir yarışın sonucu olurdu, sözleşmenin değil.

Süre ve bellek sütunları denetlenmez ve yazıda kullanılmaz. 3. senaryo `HybridCache`'in
ilk kurulduğu senaryo olduğu için altyapının ısınma maliyetini üstleniyor; o sayı
senaryonun değil sıranın maliyeti. Denetlenen tek sayı kaynak çağrısı adedidir.
Laboratuvar son hâliyle üst üste altı kez koşturuldu ve altısında da aynı sayıları verdi.
