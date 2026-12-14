# Lab_53 — Contains ile Id Listesi: Aynı Sorgunun 100 Çalıştırmasında EF Core SQL'i Kaç Kez Üretti

İlgili yazı: [#53 — Contains ile Id Listesi](https://blog.furkantural.com/Home/Post/53)

Bu yazının dört laboratuvarı var. Dördü de `Where(y => ids.Contains(y.Id))` sorgusunun EF Core 10'da SQL'e nasıl
çevrildiğine bakıyor ama farklı şeyi sayıyor:

| Laboratuvar | Soru |
|---|---|
| [Lab_53_CollectionTexts](../Lab_53_CollectionTexts) | Aynı sorgu için EF Core kaç farklı SQL metni gönderiyor |
| [Lab_53_CollectionPlans](../Lab_53_CollectionPlans) | Bu metinler SQL Server'ın plan önbelleğinde kaç kayıt bırakıyor |
| [Lab_53_CollectionParameters](../Lab_53_CollectionParameters) | Tek bir sorgu için kaç parametre gidiyor; liste ne zaman tek JSON parametresine dönüyor |
| **Lab_53_CollectionSqlCache** (bu) | Aynı sorgunun 100 çalıştırmasında EF Core SQL'i kaç kez üretiyor |

## İddia

EF Core bir LINQ sorgusunu iki aşamada önbelleğe alıyor: ifade ağacının derlenmiş hâli (yazı #34'ün konusu) ve
o derlenmiş sorgunun ürettiği SQL komutu. İkinci önbellek `RelationalCommandCache`; karşılık bulamazsa SQL
üreticisini (`IQuerySqlGeneratorFactory.Create()`) kurup metni baştan üretiyor. Laboratuvar bu fabrikayı
`ReplaceService` ile sayan bir alt sınıfla değiştiriyor.

Laboratuvar SQL Server'da kendi tablosunu (`Lab53_UretimYazilari`, 3.000 satır) kuruyor ve bitince kaldırıyor;
tohum verisine dokunmuyor. Her senaryo aynı sorguyu 100 kez çalıştırıyor ve her çalıştırmanın beklenen satır
sayısını döndürdüğünü denetliyor. Ölçülen birim "SQL üretimi": 100 çalıştırmada SQL üreticisinin kaç kez kurulduğu.

## Kanıt

```text
Senaryo                                                                    SQL üretimi  Beklenen      Süre     Bellek  Sonuç
─────────────────────────────────────────────────────────────────────────  ───────────  ─────────  ───────  ─────────  ─────
1) Skaler parametre, 100 farklı Id                                                   1  = 1          57 ms     2,7 MB  GEÇTİ
2) EF Core 10 varsayılanı, 7 elemanlı 100 farklı liste                             100  = 100        89 ms     3,9 MB  GEÇTİ
3) EF Core 10 varsayılanı, aynı 7 elemanlı liste 100 kez                           100  = 100        42 ms     3,6 MB  GEÇTİ
4) UseParameterizedCollectionMode(Parameter), 7 elemanlı 100 farklı liste            1  = 1          41 ms     2,0 MB  GEÇTİ
5) UseParameterizedCollectionMode(Constant), 7 elemanlı 100 farklı liste           100  = 100        69 ms     2,4 MB  GEÇTİ
6) Varsayılan mod, sorguda EF.Parameter(ids), 7 elemanlı 100 farklı liste            1  = 1          31 ms     2,0 MB  GEÇTİ
```

## Okuma notları

- **Skaler parametreli sorgu bir kez üretiliyor.** Komut önbelleğinin anahtarı parametre değerlerini değil, null
  olup olmadıklarını taşıyor; 100 farklı Id ilk çalıştırmada üretilen metni kullandı (1).
- **Varsayılan modda liste komut önbelleğini kapatıyor.** Liste parametrelere açılırken EF Core parametre
  değerlerini okumak zorunda; `ParametersCacheDecorator.GetAndDisableCaching()` bunu yapıyor ve
  `RelationalCommandCache` üretilen komutu önbelleğe koymuyor. Her çalıştırma SQL'i baştan üretti: 100 (2). Liste
  hiç değişmese de sonuç aynı (3); önbellek değerlere göre değil, sorgunun biçimine göre kapanıyor.
- **Tek JSON parametresinde önbellek açık kalıyor.** `Parameter` modunda ve `EF.Parameter(ids)` ile metin listeye
  bağlı değil; ilk çalıştırma üretti, 99'u önbellekten (4, 6).
- **`Constant` da her seferinde üretiyor.** Değerler metnin içinde olduğu için her çalıştırma yeni bir metin (5).
- **Her senaryonun kendi etiketi var.** Mod, derlenmiş sorgu önbelleğinin anahtarında yok; etiketsiz 4. senaryo
  ilk koşuda 2. senaryonun derlenmiş hâlini kullandı ve 1 yerine 100 verdi. Ayrıntısı
  [Lab_53_CollectionParameters](../Lab_53_CollectionParameters) 13. senaryoda.
- **Fabrika EF Core'un iç API'si.** `SqlServerQuerySqlGeneratorFactory` `Internal` ad alanında; proje `EF1001`
  uyarısını bu yüzden kapatıyor. Sayaç yalnızca ölçüm için var.

## Çalıştır

```powershell
dotnet run --project Labs/Lab_53_CollectionSqlCache
```

SQL Server gerekir; bağlantı dizesi `ConnectionStrings:LabsConnection` (user-secrets ya da
`FTLABS_ConnectionStrings__LabsConnection`). Laboratuvar kendi tablosunu kurar ve bitince kaldırır.

## Neden bu sayılar sabit

Üretim sayısı komut önbelleğinin açık ya da kapalı olmasından geliyor; bu da yalnızca sorgunun biçimine ve modun
ne olduğuna bağlı. EF Core 10.0.16 ve SQL Server 2022 üzerinde laboratuvar 20 kez çalıştırıldı ve 20'sinde de
aynı altı sayıyı verdi.
