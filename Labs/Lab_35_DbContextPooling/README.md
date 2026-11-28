# Lab_35 — DbContext Havuzu

İlgili yazı: [#35 — DbContext Havuzu](https://blog.furkantural.com/Home/Post/35)

## İddia

İki kiracı var: **A'nın 10, B'nin 15 notu**. Context'te bir `KiraciId` alanı duruyor ve
notlara bağlı global sorgu süzgeci `n => n.KiraciId == KiraciId`. Her senaryoda **20 istek
sırayla** geliyor; her istek kendi DI kapsamını açıyor, context'i oradan alıyor, notları okuyor.
Değişen şey context'in **nasıl kaydedildiği** (`AddDbContext`, `AddDbContextPool`,
`AddPooledDbContextFactory`) ve kiracının ona **ne zaman yazıldığı**. Ölçülen şey isteklerin
gördüğü, **kendilerine ait olmayan satırların** toplamı.

`AddDbContext`'ten `AddDbContextPool`'a geçmek tek satırlık bir performans değişikliği gibi
görünür. Değişen şey şudur: context artık istekle birlikte doğup ölmez, bir sonraki isteğe
devredilir. EF devretmeden önce kendi durumunu temizler; sınıfa sizin eklediğiniz bir alanı
temizlemez.

## Kanıt

```text
Senaryo                                                                                         Yabancı satır  Beklenen      Süre     Bellek  Sonuç
──────────────────────────────────────────────────────────────────────────────────────────────  ─────────────  ─────────  ───────  ─────────  ─────
1) AddDbContext, kiracı yalnız varsa atanıyor, araya kiracısız istekler                                     0  = 0          81 ms     3,0 MB  GEÇTİ
2) AddDbContextPool, aynı kod                                                                             125  = 125        15 ms     452 KB  GEÇTİ
3) AddDbContextPool, kiracı her istekte koşulsuz atanıyor                                                   0  = 0           7 ms     434 KB  GEÇTİ
4) AddDbContext, kiracı kurucuda okunuyor, A ve B dönüşümlü                                                 0  = 0          17 ms     2,5 MB  GEÇTİ
5) AddDbContextPool, aynı kurucu                                                                          100  = 100        11 ms     449 KB  GEÇTİ
6) AddDbContextPool, önceki isteğin izlediği varlıklar                                                      0  = 0          19 ms     951 KB  GEÇTİ
7) AddPooledDbContextFactory, kiracıyı her kiralamada atayan fabrika, araya kiracısız istekler              0  = 0          16 ms     410 KB  GEÇTİ
```

Okuma notları:

- **1, hatanın gizlendiği yer.** İstek dizisi A, kiracısız, B, kiracısız… Ara kod kiracıyı
  yalnızca varsa atıyor (`if (kiraci is not null) db.KiraciId = kiraci;`). Kiracısız istekte
  alan hiç yazılmıyor ve `null` kalıyor; süzgeç hiçbir satır döndürmüyor. Kod hatalı, ama her
  istek yeni bir context aldığı için atanmayan alanın değeri her seferinde varsayılan. Sonuç 0.
- **2, aynı kod, havuzla.** Tek fark kayıt satırı. 20 isteğin hepsine aynı context örneği gitti
  ve havuz onu geri alırken `KiraciId`'ye dokunmadı. A'dan sonra gelen 5 kiracısız istek A'nın
  10 notunu, B'den sonra gelen 5 istek B'nin 15 notunu gördü: 5 × 10 + 5 × 15 = 125.
- **3, 2'nin tek değişkenli düzeltmesi.** Atama koşulsuz: kiracısız istekte alana `null`
  yazılıyor. Aynı örnek yine 20 kez kullanıldı, sızan satır yok.
- **4, kiracıyı kurucuda okumak.** Context kiracıyı kurucusunda, isteğin bağlamından okuyor
  (`IHttpContextAccessor`'ın yerini tutan, `AsyncLocal` tabanlı bir tekil servis). Kurucu her
  istekte çalıştığı için her istek kendi kiracısını okudu. Sonuç 0.
- **5, aynı kurucu, havuzla.** EF Core 10 havuzlanan bir context'in kurucusuna seçenekler
  dışında servis de verebiliyor; bu servisi havuzun servis sağlayıcısından çözüyor. Kurucu yalnız
  bir kez, ilk istekte çalıştı. İlk istek A'ydı: 10 B isteğinin her biri A'nın 10 notunu gördü,
  toplam 100. A isteklerinin gördüğü doğruydu, yani hata yalnız bir kiracının şikâyetiyle
  görünür.
- **6, EF kendi durumunu temizliyor.** Her istek kendi notlarını **izleyerek** okudu ve aynı
  örnek 20 kez kullanıldı, ama hiçbir istek değişiklik izleyicisinde önceki isteğin varlığını
  bulmadı. Havuz örneği geri alırken izlenen varlıkları, değişiklik izleyicisinin ayarlarını ve
  olay işleyicilerini sıfırlıyor. Sizin eklediğiniz alan bu listede yok.
- **7, belgelenen kalıp.** 2'nin istek dizisi, havuzda yine tek örnek. Kiracıyı istek kodu
  değil, context'i kiralayan kapsamlı fabrika yazıyor; her kiralamada, kiracı yoksa `null`
  olarak. Atamayı unutacak bir ara kod kalmıyor.

## Çalıştır

```powershell
dotnet run
```

Veritabanı gerekir (bkz. depo kökündeki README, Kurulum). Tohum verisine dokunulmaz.

## Neden bu sayılar sabit

**İstekler sırayla gelir.** Havuz bir `ConcurrentQueue`'dur: kiralanan örnek geri verilince
kuyruğa girer, sonraki kiralama onu çıkarır. Sırayla gelen isteklerde kuyrukta hep tek örnek
olur, yani her istek bir öncekinin örneğini alır. Eşzamanlı gelen isteklerde hangi isteğin hangi
örneği alacağı zamanlamaya bağlıdır; sızıntı yine olur, ama kimden kime olduğu her seferinde
değişir. Laboratuvar sırayı sabitleyerek sayıyı sabitliyor; gerçek bir sunucuda sayı değil
**olasılık** vardır.

**Laboratuvar kendi tablosunu kurar.** Tohum verisinde kiracıya benzeyen bir sütun yok. Program
başlarken `Lab35_Notlar` tablosunu kurup 10 A, 15 B notu yazıyor, sonunda tabloyu kaldırıyor.
Başka laboratuvarlar bu tabloyu okumaz. `DataSandbox` kullanılmadı: havuzdaki her context kendi
bağlantısını açtığı için tek bir transaction bütün istekleri kapsayamaz.

Beklentiler ölçümden değil EF Core 10 kaynağından geliyor ve koda gömülü:

- `AddDbContext` context'i kapsamlı kaydeder, her kapsam yeni bir örnek kurar → atanmayan alan
  her istekte varsayılan → 0
- `DbContextPool.Rent` kuyruk boşsa yeni örnek kurar, değilse kuyruktakini verir; `Return`
  örneği `ResetState` ile sıfırlayıp kuyruğa koyar → 1 örnek
- `ResetState` yalnızca EF'in sıfırlanabilir iç servislerini (değişiklik izleyicisi vb.)
  sıfırlar; kiralamada değişiklik izleyicisi ayarları ve olay işleyicileri örnek kurulduğu
  andaki anlık görüntüye döner. Context sınıfına eklenen alan hiçbirinde yok → 125
- havuzun etkinleştiricisi kurucuda `DbContextOptions` dışında parametre varsa onu havuza
  verilen servis sağlayıcıdan çözer; kurucu yalnızca yeni örnek kurulurken çalışır → 100
- değişiklik izleyicisi iç durumdur ve sıfırlanır → 0
- `AddPooledDbContextFactory` aynı havuzu kullanır; atamayı fabrika her kiralamada yapar → 0

Kurulumun gerçekten kurulduğu her senaryoda ayrıca denetlenir ve kurulmadıysa senaryo
fırlatır: context kurucusunun kaç kez çalıştığı (`AddDbContext`'te 20, havuzda 1), her isteğin
gördüğü satırların ya boş ya da **tek bir kiracının tam kümesi** olduğu (süzgeç gerçekten
süzüyor, kısmi okuma yok) ve 6'da her isteğin değişiklik izleyicisinde okuduğu kadar kendi
notunu bulduğu (izleme gerçekten oldu).

Süre ve bellek sütunları denetlenmez ve yazıda kullanılmaz. 1. senaryo modelin ilk kurulduğu
senaryo olduğu için ısınma maliyetini üstleniyor. Denetlenen tek sayı yabancı satır adedidir.
Laboratuvar üst üste altı kez koşturuldu ve altısında da aynı sayıları verdi.
