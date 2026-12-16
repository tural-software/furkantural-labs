# Lab_60 — Yakalanan HttpContext: İstekten Sonra Çalışan 10 Arka Plan İşinin Kaçı Doğru Kullanıcıyı Okudu

İlgili yazı: [#60 — HttpContext'i Arka Plana Taşımak](https://blog.furkantural.com/Home/Post/60)

## İddia

Bir uç, isteğin içinde `Task.Run` ile bir arka plan işi başlatıp hemen `202` dönüyor. İş, isteğin kullanıcısını
sonradan okuyor: bir denetim kaydına "bunu kim yaptı" yazmak için. Kullanıcıya hangi nesneden ulaştığı, işin
istekten ne yakaladığına bağlı: `HttpContext`'in kendisi, `IHttpContextAccessor`, `Request.Headers`,
`HttpContext.User` ya da isteğin içinde kopyalanmış bir `string`.

Laboratuvar işin okuduğu anı üç pencereye koyuyor:

| Pencere | Sıra |
|---|---|
| İstek bitmeden | Uç, işi başlattıktan sonra onu bekliyor; iş istek sürerken okuyor |
| Bağlantı kapandıktan sonra | İstek `Connection: close` taşıyor; istemci yanıtı alıp sunucunun bağlantıyı kapatmasını bekliyor, iş ondan sonra okuyor |
| Aynı bağlantıdaki sonraki istek sırasında | İstemci aynı TCP bağlantısından başka bir kullanıcıyla ikinci bir istek gönderiyor; iş, o istek sürerken okuyor |

Kestrel bir HTTP/1.1 bağlantısının istek bağlamını bağlantı boyunca saklayıp sonraki istekte yeniden kullanıyor:
`HostingApplication.CreateContext`, bağlantının `IHostContextContainer`'ında duran `DefaultHttpContext`'i yeni
isteğin özellikleriyle yeniden başlatıyor. İstek bittiğinde `DisposeContext` aynı nesneyi `Uninitialize` ile
boşaltıyor. `IHttpContextAccessor` kayıtlıysa `DisposeContext` saklanan bağlamı bırakıyor ve sonraki istek yeni bir
nesne alıyor. Başlık koleksiyonu ise bağlamın değil bağlantının: Kestrel her istekte aynı `HttpRequestHeaders`
nesnesini sıfırlayıp yeniden dolduruyor.

Her senaryo yeni bir Kestrel kuruyor ve 10 iş çalıştırıyor, her iş yeni bir bağlantıda. İşi başlatan isteğin
kullanıcısı `ayse-<n>`, sonraki isteğinki `mehmet-<n>`. Ölçülen birim "Doğru": kendisini başlatan isteğin
kullanıcısını okuyan iş. Doğru okumayan her iş ayrıca sınıflanıyor: istisna (`ObjectDisposedException`), boş değer
ya da sonraki isteğin kullanıcısı. Senaryonun beklediğinden başka bir sınıf çıkarsa laboratuvar istisnayla düşüyor.

## Kanıt

```text
Senaryo                                                                                 Doğru  Beklenen      Süre     Bellek  Sonuç
─────────────────────────────────────────────────────────────────────────────────────  ──────  ─────────  ───────  ─────────  ─────
1) HttpContext — iş, istek bitmeden okudu                                                  10  = 10        388 ms     1,9 MB  GEÇTİ
2) HttpContext — iş, bağlantı kapandıktan sonra okudu                                       0  = 0          46 ms     1,5 MB  GEÇTİ
3) HttpContext — iş, aynı bağlantıdaki sonraki istek sırasında okudu                        0  = 0          26 ms     1,4 MB  GEÇTİ
4) Request.Headers — iş, sonraki istek sırasında okudu                                      0  = 0          31 ms     1,4 MB  GEÇTİ
5) Request.Headers — iş, bağlantı kapandıktan sonra okudu                                   0  = 0          23 ms     1,3 MB  GEÇTİ
6) HttpContext.User — iş, sonraki istek sırasında okudu                                    10  = 10         24 ms     1,4 MB  GEÇTİ
7) Kopyalanan ad — iş, sonraki istek sırasında okudu                                       10  = 10         30 ms     1,4 MB  GEÇTİ
8) AddHttpContextAccessor + HttpContext — iş, sonraki istek sırasında okudu                 0  = 0          29 ms     1,5 MB  GEÇTİ
9) AddHttpContextAccessor + IHttpContextAccessor — iş, istek bitmeden okudu                10  = 10         24 ms     1,3 MB  GEÇTİ
10) AddHttpContextAccessor + IHttpContextAccessor — iş, sonraki istek sırasında okudu       0  = 0          25 ms     1,5 MB  GEÇTİ
11) AddHttpContextAccessor + Request.Headers — iş, sonraki istek sırasında okudu            0  = 0          30 ms     1,5 MB  GEÇTİ
```

Sınıflar her çalıştırmada denetleniyor: 2 ve 8'de 10 işin 10'u `ObjectDisposedException` aldı; 3, 4 ve 11'de 10 işin
10'u sonraki isteğin kullanıcısını okudu; 5 ve 10'da 10 işin 10'u boş değer okudu. 10'da boş değer yalnızca
erişimcinin `HttpContext`'i `null` olduğunda sayılıyor; erişimci bir bağlam verip o bağlamda ad bulunmasaydı
laboratuvar istisnayla düşerdi. Sonraki istek penceresinde,
sonraki isteğin işi başlatan istekle aynı `HttpContext` nesnesini alıp almadığı da her tekrarda denetleniyor:
erişimci kayıtlı değilken 10 tekrarın 10'unda aynı nesne, kayıtlıyken 10 tekrarın 0'ında.

**5. senaryonun ilk beklentisi 10'du ve tutmadı.** Gerekçe şuydu: Kestrel başlıkları bir sonraki isteğin başında
sıfırlıyor, `Connection: close` ile sonraki istek gelmeyeceği için iş isteğin kendi başlığını okumalı. İlk
çalıştırmada 10 işin 10'u boş değer okudu ve laboratuvar istisnayla düştü. Kestrel'in kaynağı ikinci bir sıfırlama
noktası gösterdi: `Http1Connection.OnRequestProcessingEnded`, bağlantının istek döngüsü biterken de `Reset()`
çağırıyor ve `Reset()` başlık koleksiyonunu temizliyor. Beklenti bu gerekçeyle 0'a, sınıfı boş değere çevrildi.
Ötekilerin beklentisi ilk çalıştırmadan önce yazıldı ve değişmedi.

## Okuma notları

- **Aynı hata iki yüz gösteriyor.** Yakalanan `HttpContext`'i bağlantı kapandıktan sonra okuyan iş 10'da 10
  `ObjectDisposedException` aldı (2). Aynı kod, aynı bağlantıdan sonraki istek gelmişken okuduğunda istisna almadı;
  10 işin 10'u sonraki isteğin kullanıcısını, `mehmet-<n>`'i okudu (3). Tek istekle yapılan bir denemede görülen
  gürültülü hata, keep-alive bağlantıda sessiz bir yanlış kayda dönüşüyor.
- **Bağlamı değil yalnızca başlıkları yakalamak kurtarmıyor.** `Request.Headers` sonraki istek sırasında sonraki
  isteğin başlığını verdi (4), bağlantı kapandıktan sonra boş değer (5). İkisinde de istisna yok.
- **İsteğe özgü nesneler güvenli.** `HttpContext.User`, kimlik doğrulamanın o istek için kurduğu `ClaimsPrincipal`;
  sonraki istek kendi nesnesini aldı ve 10 işin 10'u doğru kullanıcıyı okudu (6). İsteğin içinde kopyalanan ad da
  10'da 10 (7).
- **`AddHttpContextAccessor` yakalanan bağlamı değiştiriyor.** Kayıt varken sonraki istek yeni bir `HttpContext`
  nesnesi aldı; yakalanan eski nesne boşaltılmış kaldı ve 10 işin 10'u `ObjectDisposedException` aldı (8). Kod
  değişmedi, yalnızca bir servis kaydı eklendi; sessiz yanlış okuma gürültülü bir hataya döndü.
- **Erişimci başka kullanıcıyı göstermiyor, hiç kimseyi göstermiyor.** `Task.Run` isteğin yürütme bağlamını işe
  taşıdığı için erişimci istek sürerken o isteği gösterdi (9). İstek bitince erişimci, paylaşılan tutucudaki bağlamı
  `null`'a çekiyor; sonraki istek sırasında okuyan 10 işin 10'unda `HttpContext` `null` döndü (10).
- **Erişimci kaydı başlık koleksiyonunu korumuyor.** Kayıt varken de `Request.Headers` sonraki isteğin başlığını
  verdi (11). Koleksiyon bağlamın değil bağlantının nesnesi.

## Çalıştır

```powershell
dotnet run --project Labs/Lab_60_CapturedHttpContext
```

Veritabanı gerekmez.

## Neden bu sayılar sabit

Okuma anı zamanlamaya bırakılmıyor. İş bir `TaskCompletionSource` kapısında bekliyor ve kapıyı laboratuvar açıyor:
istek penceresinde uç, bağlantı penceresinde istemci sunucunun bağlantıyı kapattığını gördükten sonra, sonraki
istek penceresinde ikinci isteğin ucu. Kapıyı açan taraf işin okumasını bitirmesini bekliyor. İstekler
`HttpClient`'ın havuzundan değil, elle yazılmış tek bir TCP bağlantısından gidiyor; böylece iki isteğin aynı
bağlantıda olduğu varsayım değil, kurulum. Kestrel yalnızca HTTP/1.1 konuşuyor ve bir bağlantıdaki istekleri sırayla
işliyor: ikinci isteğin ucu çalışırken birincinin bağlamı `DisposeContext`'ten geçmiş oluyor. Bağlantı penceresinde
istemci, yanıtı aldıktan sonra soketten `0` bayt okuyana kadar bekliyor; Kestrel soketi istek döngüsü ve
`DisposeContext` bittikten sonra kapatıyor. Saat yok, rastgele değer yok. Laboratuvar ASP.NET Core 10.0.16 üzerinde
20 kez çalıştırıldı ve 20'sinde de aynı on bir sayıyı verdi.
