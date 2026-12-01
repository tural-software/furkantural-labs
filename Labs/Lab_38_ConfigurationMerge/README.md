# Lab_38 — Konfigürasyon Birleştirme

İlgili yazı: [#38 — Konfigürasyon Birleştirme](https://blog.furkantural.com/Home/Post/38)

## İddia

`appsettings.json`'da CORS için **üç** izinli adres var: yerel, hazırlık ve test.
`appsettings.Production.json` ya da bir ortam değişkeni listeyi üretim için **tek** adresle
değiştiriyor. Değişen şey listenin nasıl yazıldığı ve nasıl bağlandığı. Ölçülen şey, uygulamanın
elinde kalan **izinli adres sayısı**.

Konfigürasyon katmanları dosyaları değil anahtarları birleştirir, ve dizi diye bir şey yoktur:
`IzinliAdresler:0`, `IzinliAdresler:1`, `IzinliAdresler:2` diye üç ayrı anahtar vardır. Bağlayıcı
da listeyi yeniden kurmaz; elindeki listeye ekler.

## Kanıt

```text
Senaryo                                                     Adres  Beklenen      Süre     Bellek  Sonuç
─────────────────────────────────────────────────────────  ──────  ─────────  ───────  ─────────  ─────
1) Ortam dosyasında tek elemanlı dizi                           3  = 3          77 ms     169 KB  GEÇTİ
2) Ortam değişkeniyle 0. eleman                                 3  = 3           3 ms      70 KB  GEÇTİ
3) Ortam dosyasında boş dizi                                    3  = 3           6 ms      57 KB  GEÇTİ
4) Liste yalnızca ortam dosyasında                              1  = 1           5 ms      35 KB  GEÇTİ
5) Sınıfta varsayılan değer                                     2  = 2           2 ms      51 KB  GEÇTİ
6) Aynı bölüm iki kez bağlanıyor                                2  = 2           4 ms      41 KB  GEÇTİ
7) Elle Bind, ortam dosyası üç kez yeniden yüklendi             4  = 4           3 ms      45 KB  GEÇTİ
8) IOptionsMonitor, ortam dosyası üç kez yeniden yüklendi       1  = 1           6 ms      64 KB  GEÇTİ
```

Okuma notları:

- **1, başlangıç noktası.** Üretim dosyası tek adres yazdı ve uygulama üç adresle açıldı:
  `https://www.ornek.com`, `https://hazirlik.ornek.com`, `https://test.ornek.com`. Üretim dosyası
  yalnızca `:0` anahtarını getirdi ve yalnızca onu ezdi; `:1` ve `:2` temel dosyadan geldi. Hata yok,
  uyarı yok, hazırlık ve test adresleri üretimde izinli.
- **2, kaynak değişince kural değişmiyor.** `Cors__IzinliAdresler__0` aynı `:0` anahtarını ortam
  değişkeninden yazdı. Sonuç 1'le aynı.
- **3, boş dizi bir şey silmez.** `"IzinliAdresler": []` yalnızca `IzinliAdresler` anahtarına boş bir metin
  yazdı. Çocuk anahtarlara dokunmadı. Listeyi boşaltmak istenmişti; üç adresin üçü de temel
  dosyadan geldi ve ilk adres hâlâ `https://localhost:5001`.
- **4, doğrusu.** Liste temel dosyada hiç yok, yalnızca ortam dosyasında var. Birleşecek ikinci liste
  olmadığı için sayı 1. Temel dosya bölümün geri kalanını (`OnbellekSaniye`) vermeye devam ediyor.
- **5, kaynaklar doğru, sınıf değil.** Kaynaklar 4'le aynı. Ama `IzinliAdresler` sınıfta
  `["https://localhost:5001"]` ile başlıyor. Bağlayıcı yeni liste kurmadı; var olan listeye ekledi.
  Varsayılan olarak yazılan yerel adres üretimde izinli.
- **6, iki kayıt, bir örnek.** `Configure<CorsAyarlari>(...)` ve `AddOptions<CorsAyarlari>().BindConfiguration("Cors")`
  aynı örneğin üzerinde sırayla çalıştı. İkincisi ilkinin doldurduğu listeye ekledi; aynı adres iki
  kez var.
- **7, her yükleme bir ekleme.** Singleton bir ayar nesnesi değişiklik bildirimini dinleyip kendini
  `Bind` ile tazeliyor. Dosya üç kez yeniden yüklendi ve her seferinde aynı tek adresi okudu. Liste
  1 + 3 = 4 adrese çıktı. Uygulama açık kaldıkça büyümeye devam eder.
- **8, aynı yükleme, doğru tüketici.** `IOptionsMonitor` her değişiklikte yeni bir örnek kurdu ve
  onu bir kez bağladı. Üç yüklemeden sonra da sayı 1.

## Çalıştır

```powershell
dotnet run
```

Veritabanı ve web sunucusu gerekmez. Laboratuvar her senaryo için geçici bir klasöre
`appsettings.json` ve gerekirse `appsettings.Production.json` yazar, yapılandırmayı kurar, ölçer ve
klasörü siler. 2. senaryonun ortam değişkeni yalnızca süreç içinde tanımlanır ve senaryo bitince
kaldırılır.

## Neden bu sayılar sabit

**Her senaryo kendi dosyalarıyla çalışır.** Dosya izleme kapalıdır (`reloadOnChange: false`);
yeniden yükleme, ortam dosyasının sağlayıcısında `Load()` çağrılarak elle ve sırayla yapılır. Sayılan
şey bağlanan listenin uzunluğudur; zamanlamaya bağlı değildir.

Beklentiler ölçümden değil .NET 10 kaynağından geliyor ve koda gömülü:

- JSON ayrıştırıcı dizinin her elemanını `IzinliAdresler:<sıra>` anahtarına yazar. Kök, bir bölümün
  çocuklarını bütün sağlayıcılardan toplayıp büyük/küçük harf duyarsız tekilleştirir; bir anahtarın
  değeri için sağlayıcıları sondan başa dolaşır ve ilk bulduğunu alır → 3
- ortam değişkeni sağlayıcısı `__`'yi `:`'ya çevirir; sonuç aynı `:0` anahtarı → 3
- boş dizi, ayrıştırıcıda dizinin kendi anahtarına boş metin yazar. Bağlayıcı bölümün değerini
  `List<string>`'e çeviremez, çocuklara geçer; çocuklar temel dosyadan gelir → 3
- tek kaynakta tek eleman → 1
- bağlayıcı, özelliğin mevcut değerini getter ile okur ve boş değilse `ICollection<T>.Add` ile ona
  ekler; diziler için de eskiyi kopyalayıp sonuna ekler → 1 + 1 = 2
- `OptionsFactory` örneği bir kez kurar ve kayıtlı her `IConfigureOptions`'ı sırayla aynı örneğe
  uygular → 1 + 1 = 2
- dosya sağlayıcısı `Load()` sonunda kendi yeniden yükleme işaretini tetikler; kök bunu tek bir
  değişiklik bildirimine çevirir; her bildirimde `Bind` bir adres ekler → 1 + 3 = 4
- `OptionsMonitor` değişiklikte önbellekteki örneği atar ve `OptionsFactory` yeni bir örnek kurar → 1

Kurulumun gerçekten kurulduğu her senaryoda ayrıca denetlenir ve kurulmadıysa senaryo fırlatır:
listenin ilk adresi beklenen adres olmalı (3 ve 5'te `https://localhost:5001`, diğerlerinde
`https://www.ornek.com`). 3'te ortam dosyasının sağlayıcısı `Cors:IzinliAdresler` anahtarında boş metin
tutmalı ve bu anahtarın altında hiç çocuk anahtar getirmemeli. 4'te `OnbellekSaniye` temel dosyadaki
600 olmalı. 7'de tam üç değişiklik bildirimi gelmeli; 8'de izleyici tam üç değişiklik görmeli ve
yüklemeden sonraki örnek öncekinden farklı olmalı.

Süre ve bellek sütunları denetlenmez ve yazıda kullanılmaz. Laboratuvar üst üste altı kez
koşturuldu ve altısında da aynı sayıları verdi.
