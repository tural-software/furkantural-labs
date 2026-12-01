# Lab_37 — Transient IDisposable

İlgili yazı: [#37 — Transient IDisposable](https://blog.furkantural.com/Home/Post/37)

## İddia

`Baglanti` transient kayıtlı ve `IDisposable`. Bir singleton, arka plan işçisi gibi, **bin iş**
çalıştırıyor ve her iş bir `Baglanti` kullanıyor. Değişen şey nesnenin nasıl elde edildiği:
singleton'a gelen `IServiceProvider`'dan, bağımlılık olarak, fabrika kaydıyla,
`ActivatorUtilities` ile, her iş için açılan bir scope'tan. Ölçülen şey, işler bittikten sonra
**kök kabın elinde kalan**, yani ancak kök kapanırken Dispose edilen `Baglanti` sayısı.

Transient "her seferinde yeni nesne" demektir, "işi bitince bırakılan nesne" demek değildir. Kap,
oluşturduğu her `IDisposable`'ı onu çözen scope kapanana kadar tutar. Kök ise uygulama
kapanana kadar kapanmaz.

## Kanıt

```text
Senaryo                                                    Kökte kalan  Beklenen      Süre     Bellek  Sonuç
─────────────────────────────────────────────────────────  ───────────  ─────────  ───────  ─────────  ─────
1) Singleton'a gelen IServiceProvider'dan çöz                    1.000  = 1000       30 ms     106 KB  GEÇTİ
2) Çözülen tür IDisposable değil, bağımlılığı öyle               1.000  = 1000        1 ms     154 KB  GEÇTİ
3) Kayıt fabrikayla                                              1.000  = 1000        1 ms      64 KB  GEÇTİ
4) Çözülen nesne using ile kapatılıyor                           1.000  = 1000        0 ms     104 KB  GEÇTİ
5) ActivatorUtilities.CreateInstance<Baglanti>, using ile            0  = 0           3 ms      58 KB  GEÇTİ
6) ActivatorUtilities.CreateInstance<RaporUretici>               1.000  = 1000        2 ms      88 KB  GEÇTİ
7) Her iş kendi scope'unda, using ile                                0  = 0           1 ms     282 KB  GEÇTİ
8) Scope açılıyor, kapatılmıyor                                      0  = 0           1 ms     283 KB  GEÇTİ
```

Okuma notları:

- **1, başlangıç noktası.** Singleton bir isteğin scope'unda ilk kez çözüldü; buna rağmen
  kurucusuna gelen `IServiceProvider` o scope değil, kökün kendisi. Singleton'lar kökte kurulur
  ve kurulurken içinde bulundukları scope kök olur. Her iş bir `Baglanti` istedi, kök her birini
  kapanırken Dispose etmek için listesine ekledi. Uygulama açık kaldıkça liste büyüdü.
  `ValidateScopes` ve `ValidateOnBuild` açıktı; ikisi de bunu hata saymıyor.
- **2, istenen tür önemli değil.** `RaporUretici` `IDisposable` değil ve listeye girmedi. Kurucusuna
  verilen `Baglanti` girdi. Kap, istediğiniz türe değil, bağımlılık ağacının her düğümünde
  oluşturduğu nesneye bakıyor.
- **3, fabrika kaydı da aynı.** `AddTransient(s => new Baglanti(...))`: `new`'i siz yazdınız ama
  fabrikayı kap çağırdı. Takibe alınma kararı kaydın yaşam süresinden geliyor, nesnenin nasıl
  kurulduğundan değil.
- **4, `using` referansı bırakmıyor.** Bin nesnenin bini de iş biterken kapandı. Kabın listesinden
  nesne çıkaran bir API yok; referanslar kökte kaldı, kök kapanırken her biri **ikinci kez**
  Dispose edildi. Kaynak kapandı ama bellek bırakılmadı. Dispose'u iki kez çağrılmaya dayanıksız
  bir sınıf burada kapanışta patlardı.
- **5, kabın görmediği nesne.** `ActivatorUtilities.CreateInstance<Baglanti>` nesneyi kendisi
  kurdu; kap onu hiç görmedi. Sahibi çağıran kod, kapatmak da onun işi. Burada `using` vardı ve
  bini de iş biterken kapandı.
- **6, aynı araç, bir bağımlılık daha.** `RaporUretici`'yi `ActivatorUtilities` kurdu, ama
  kurucu parametresini verilen sağlayıcıdan istedi. O sağlayıcı kök olduğu için `Baglanti` yine
  kökün listesine girdi. 5 bu yüzden genel bir çözüm değil.
- **7, doğrusu.** Her iş kendi scope'unu açıp `using` ile kapattı. `Baglanti` scope'un listesine
  girdi ve scope kapanınca Dispose edildi. Kökün listesi boş kaldı. ASP.NET Core her istek için
  bunu kendisi yapar; arka plan işinde bunu kuran sizsiniz.
- **8, 0 her zaman iyi değil.** Scope açıldı ama kapatılmadı. Kök alt scope'ları izlemediği için
  sayı 0. Ama bin `Baglanti`'nın hiçbiri hiç Dispose edilmedi: ne iş bitince ne kök kapanınca.
  1'de nesneler geç kapanıyordu, burada hiç kapanmıyor.

## Çalıştır

```powershell
dotnet run
```

Veritabanı ve web sunucusu gerekmez; laboratuvar her senaryo için yeni bir `ServiceCollection`
kurar, bin işi çalıştırır ve kökü kapatır.

## Neden bu sayılar sabit

**Her senaryo kendi kabında çalışır.** Her senaryo yeni bir kök kurar, aynı singleton'dan bin işi
sırayla çalıştırır ve kökü kapatır. Sayılan şey kök kapanırken yapılan `Dispose` çağrılarıdır;
zamanlamaya ya da çöp toplayıcıya bağlı değildir.

Beklentiler ölçümden değil .NET 10 kaynağından geliyor ve koda gömülü:

- transient kayıt `ResultCache`'te `Dispose` konumunu alır; çözülen nesne `IDisposable` ise
  çözüldüğü scope'un `CaptureDisposable`'ı onu listeye ekler. Singleton kurulurken kurucusuna
  verilen `IServiceProvider`, kurulduğu bağlamın scope'udur, singleton için bu köktür → 1000
- `CaptureDisposable` `IDisposable` olmayan nesneyi eklemez; bağımlılık aynı bağlamla kurulur ve
  eklenir → 1000
- fabrika kaydı `FactoryCallSite` olur ve yaşam süresi kayıttan gelir; transient için yine
  `Dispose` konumu → 1000
- scope'un listesinden çıkarma yoktur; kök kapanırken listedeki her nesne Dispose edilir → 1000
- `ActivatorUtilities` nesneyi kendisi kurar; kayıtlı örnek olarak verilen `KaynakSayaci` sabit bir
  çağrı noktasıdır ve takibe girmez → 0
- `ActivatorUtilities` kurucu parametrelerini verilen sağlayıcının `GetService`'inden ister;
  sağlayıcı kök → 1000
- alt scope kendi listesini tutar ve kapanınca Dispose eder → 0
- `CreateScope` her seferinde yeni bir `ServiceProviderEngineScope` döndürür ve kök onu izlemez
  → 0

Kurulumun gerçekten kurulduğu her senaryoda ayrıca denetlenir ve kurulmadıysa senaryo fırlatır:
tam bin `Baglanti` oluşturulduğu ve kök kapanmadan önce kaç tanesinin kapandığı. Bu sayı 4, 5 ve 7'de
1000 (nesneler iş biterken kapandı), diğerlerinde 0'dır. 8'deki 0 ile birlikte bu, oradaki bin
nesnenin hiç Dispose edilmediğini kanıtlar.

Süre ve bellek sütunları denetlenmez ve yazıda kullanılmaz. Laboratuvar üst üste altı kez
koşturuldu ve altısında da aynı sayıları verdi.
