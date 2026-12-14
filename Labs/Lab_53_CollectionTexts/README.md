# Lab_53 — Contains ile Id Listesi: Aynı LINQ Sorgusu İçin EF Core Kaç Farklı SQL Metni Gönderdi

İlgili yazı: [#53 — Contains ile Id Listesi](https://blog.furkantural.com/Home/Post/53)

Bu yazının dört laboratuvarı var. Dördü de `Where(y => ids.Contains(y.Id))` sorgusunun EF Core 10'da SQL'e nasıl
çevrildiğine bakıyor ama farklı şeyi sayıyor:

| Laboratuvar | Soru |
|---|---|
| **Lab_53_CollectionTexts** (bu) | Aynı sorgu için EF Core kaç farklı SQL metni gönderiyor |
| [Lab_53_CollectionPlans](../Lab_53_CollectionPlans) | Bu metinler SQL Server'ın plan önbelleğinde kaç kayıt bırakıyor |
| [Lab_53_CollectionParameters](../Lab_53_CollectionParameters) | Tek bir sorgu için kaç parametre gidiyor; liste ne zaman tek JSON parametresine dönüyor |
| [Lab_53_CollectionSqlCache](../Lab_53_CollectionSqlCache) | Aynı sorgunun 100 çalıştırmasında EF Core SQL'i kaç kez üretiyor |

## İddia

Laboratuvar SQL Server'da kendi tablosunu (`Lab53_MetinYazilari`, 3.000 satır, `Id` 1–3.000) kuruyor ve bitince
kaldırıyor; tohum verisine dokunmuyor. Her senaryo aynı LINQ sorgusunu farklı Id listeleriyle çalıştırıyor ve her
sorgunun listedeki kadar satır döndürdüğünü denetliyor. Değişen yalnızca listelerin uzunluğu ve EF Core'un listeyi
SQL'e çevirme modu (`UseParameterizedCollectionMode`, `EF.Parameter`, `EF.Constant`). Bir `DbCommandInterceptor`
bu tabloya giden her komutun metnini kaydediyor. Ölçülen birim "Metin": senaryo boyunca veritabanına giden
komutların kaç farklı metin olduğu.

## Kanıt

```text
Senaryo                                                                        Metin  Beklenen      Süre     Bellek  Sonuç
────────────────────────────────────────────────────────────────────────────  ──────  ─────────  ───────  ─────────  ─────
1) EF Core 10 varsayılanı, uzunluğu 1'den 100'e 100 liste                         15  = 15        149 ms    11,2 MB  GEÇTİ
2) EF Core 10 varsayılanı, 7 elemanlı 100 farklı liste                             1  = 1          71 ms     3,6 MB  GEÇTİ
3) EF Core 10 varsayılanı, uzunluğu 1'den 2.100'e 2.100 liste                     81  = 81       104294 ms  3087,0 MB  GEÇTİ
4) UseParameterizedCollectionMode(Parameter), uzunluğu 1'den 100'e 100 liste       1  = 1          45 ms     3,0 MB  GEÇTİ
5) UseParameterizedCollectionMode(Constant), uzunluğu 1'den 100'e 100 liste      100  = 100      1185 ms     4,0 MB  GEÇTİ
6) UseParameterizedCollectionMode(Constant), 7 elemanlı 100 farklı liste         100  = 100        63 ms     2,5 MB  GEÇTİ
7) Varsayılan mod, sorguda EF.Parameter(ids), uzunluğu 1'den 100'e 100 liste       1  = 1          31 ms     3,0 MB  GEÇTİ
8) Varsayılan mod, sorguda EF.Constant(ids), uzunluğu 1'den 100'e 100 liste      100  = 100       282 ms     4,1 MB  GEÇTİ
```

3\. senaryonun hesabı, EF Core'un kova tablosundan:

| Liste uzunluğu | Kova | Giden parametre | Farklı metin |
|---|---|---|---|
| 1–5 | 1 | uzunluğun kendisi | 5 |
| 6–150 | 10 | 10, 20 … 150 | 15 |
| 151–750 | 50 | 200, 250 … 750 | 12 |
| 751–2.000 | 100 | 800, 900 … 2.000 | 13 |
| 2.001–2.070 | 10 | 2.010, 2.020 … 2.070 | 7 |
| 2.071–2.098 | 1 | uzunluğun kendisi | 28 |
| 2.099–2.100 | — | tek JSON parametresi | 1 |
| **Toplam** | | | **81** |

## Okuma notları

- **EF Core 10 listeyi tek tek parametreye açıyor ve uzunluğu kovaya tamamlıyor.** Varsayılan mod
  `ParameterTranslationMode.MultipleParameters`; liste `IN (@ids1, @ids2, …)` olarak gidiyor. Kova
  `SqlServerSqlNullabilityProcessor.CalculateParameterBucketSize`'dan geliyor; eksik kalan yerler listenin son
  değeriyle dolduruluyor. Değerler metne girmediği için aynı uzunluktaki 100 farklı liste tek metin üretti (2).
  Uzunluğu 1'den 100'e giden 100 liste 15 metin üretti (1), 1'den 2.100'e giden 2.100 liste 81 (3).
- **2.098'i aşan sorgu tek JSON parametresine dönüyor.** SQL Server komut başına 2.100 parametre kabul ediyor,
  EF Core `2100 - 2`'de duruyor (`MaxParameterCount`). Sınırı aşan uzunluklarda liste `OPENJSON(@ids)` ile
  açılıyor (EF'e bildirilen uyumluluk seviyesi JSON işlevlerini destekliyorsa; ayarlanmazsa EF Core 10'da 150); 2.099 ve 2.100 aynı metni üretti. Sınırın sorgunun toplam parametresine baktığını
  [Lab_53_CollectionParameters](../Lab_53_CollectionParameters) gösteriyor.
- **EF Core 8 ve 9'un varsayılanı tek JSON parametresiydi** (EF'e bildirilen uyumluluk seviyesi 130 ve üstündeyse).
  `UseParameterizedCollectionMode(Parameter)` bu davranışı geri getiriyor: uzunluk ne olursa olsun 1 metin (4). `EF.Parameter(ids)` aynı şeyi yalnızca o sorgu
  için yapıyor (7).
- **`Constant` değerleri metne yazıyor.** Her farklı liste ayrı bir metin: uzunluk aynı olsa bile 100 liste
  100 metin (5, 6). `EF.Constant(ids)` bunu yalnızca o sorgu için yapıyor (8).
- **Her senaryonun kendi etiketi var.** Mod, derlenmiş sorgu önbelleğinin anahtarında yok; etiketsiz bir
  sorgu, aynı biçimdeki başka bir senaryonun derlenmiş hâlini kullanıp onun modunu taşırdı. İlk koşuda bu oldu;
  ayrıntısı [Lab_53_CollectionParameters](../Lab_53_CollectionParameters) 13. senaryoda.
- **Süre ve Bellek sütunları kanıtın parçası değil.** 3. senaryonun 2.100 sorgusu bu makinede uzun sürüyor ve
  çok ayırıyor; bu sayılar makineye ve yüke bağlı, yazıda kullanılmıyor.

## Çalıştır

```powershell
dotnet run --project Labs/Lab_53_CollectionTexts
```

SQL Server gerekir; bağlantı dizesi `ConnectionStrings:LabsConnection` (user-secrets ya da
`FTLABS_ConnectionStrings__LabsConnection`). Laboratuvar kendi tablosunu kurar ve bitince kaldırır.

## Neden bu sayılar sabit

Metin sayısı yalnızca listelerin uzunluğuna ve EF Core'un kova kurallarına bağlı; zamana, sunucunun yüküne ya da
plan önbelleğinin durumuna bağlı değil. EF Core 10.0.16 ve SQL Server 2022 üzerinde laboratuvar 5 kez çalıştırıldı
ve 5'inde de aynı sekiz sayıyı verdi.
