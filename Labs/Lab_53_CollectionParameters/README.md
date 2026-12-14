# Lab_53 — Contains ile Id Listesi: Tek Sorgu İçin Veritabanına Kaç Parametre Gitti

İlgili yazı: [#53 — Contains ile Id Listesi](https://blog.furkantural.com/Home/Post/53)

Bu yazının dört laboratuvarı var. Dördü de `Where(y => ids.Contains(y.Id))` sorgusunun EF Core 10'da SQL'e nasıl
çevrildiğine bakıyor ama farklı şeyi sayıyor:

| Laboratuvar | Soru |
|---|---|
| [Lab_53_CollectionTexts](../Lab_53_CollectionTexts) | Aynı sorgu için EF Core kaç farklı SQL metni gönderiyor |
| [Lab_53_CollectionPlans](../Lab_53_CollectionPlans) | Bu metinler SQL Server'ın plan önbelleğinde kaç kayıt bırakıyor |
| **Lab_53_CollectionParameters** (bu) | Tek bir sorgu için kaç parametre gidiyor; liste ne zaman tek JSON parametresine dönüyor |
| [Lab_53_CollectionSqlCache](../Lab_53_CollectionSqlCache) | Aynı sorgunun 100 çalıştırmasında EF Core SQL'i kaç kez üretiyor |

## İddia

Laboratuvar SQL Server'da kendi tablosunu (`Lab53_ParametreYazilari`, 3.000 satır; `KategoriId = Id % 10`,
`YazarId = Id % 100`) kuruyor ve bitince kaldırıyor; tohum verisine dokunmuyor. Her senaryo `Contains` içeren tek
bir sorgu gönderiyor ve dönen satır sayısını aynı koşulun bellekte verdiği sayıyla karşılaştırıyor. Değişen
listenin uzunluğu, sorgudaki öteki koşullar ve EF Core'un listeyi SQL'e çevirme modu. Bir `DbCommandInterceptor`
giden komutu kaydediyor. Ölçülen birim "Parametre": senaryonun tek komutunun parametre sayısı.

## Kanıt

```text
Senaryo                                                                Parametre  Beklenen      Süre     Bellek  Sonuç
─────────────────────────────────────────────────────────────────────  ─────────  ─────────  ───────  ─────────  ─────
1) 7 elemanlı liste                                                           10  = 10         37 ms     1,5 MB  GEÇTİ
2) 11 elemanlı liste                                                          20  = 20         39 ms     193 KB  GEÇTİ
3) 151 elemanlı liste                                                        200  = 200        15 ms     484 KB  GEÇTİ
4) 2.001 elemanlı liste                                                    2.010  = 2010      506 ms     3,4 MB  GEÇTİ
5) 2.098 elemanlı liste                                                    2.098  = 2098      490 ms     3,4 MB  GEÇTİ
6) 2.099 elemanlı liste                                                        1  = 1          15 ms     729 KB  GEÇTİ
7) Aynı 7 elemanlı liste iki sıradan sütunda                                  10  = 10         16 ms     637 KB  GEÇTİ
8) Aynı 7 elemanlı liste anahtar sütunda ve sıradan bir sütunda               20  = 20          7 ms     651 KB  GEÇTİ
9) İki ayrı 1.050 elemanlı liste                                               2  = 2         466 ms     858 KB  GEÇTİ
10) 2.098 elemanlı liste + bir skaler koşul                                    2  = 2           9 ms     661 KB  GEÇTİ
11) UseParameterizedCollectionMode(Constant), 7 elemanlı liste                 0  = 0           3 ms     169 KB  GEÇTİ
12) UseParameterizedCollectionMode(Parameter), 7 elemanlı liste                1  = 1           8 ms     180 KB  GEÇTİ
13) Aynı sorgu önce varsayılan modla çalıştı, sonra Parameter moduyla         10  = 10          7 ms     283 KB  GEÇTİ
```

## Okuma notları

- **Uzunluk kovaya tamamlanıyor.** 7 elemanlı liste 10 parametreyle gitti; son 3'ü 7. değerin tekrarı (1).
  11 → 20 (2), 151 → 200 (3). Kova 2.000'i aşınca 100'den 10'a iniyor: 2.001 → 2.010 (4). 2.071–2.098 arasında
  dolgu yok (5). Kurallar `SqlServerSqlNullabilityProcessor.CalculateParameterBucketSize`'da.
- **Sınır 2.098 ve sorgunun toplamına bakıyor.** 2.099 elemanlı liste tek JSON parametresine döndü (6). Tek başına
  sığan 2.098 elemanlı listenin yanına tek bir skaler parametre eklenince toplam 2.099 oldu ve liste yine JSON'a
  döndü: 1 JSON + 1 skaler (10). İki ayrı 1.050 elemanlı liste kovayla 1.100'er, toplam 2.200 ediyor; ikisi de
  JSON'a döndü (9). Toplamı `SqlServerSqlNullabilityProcessor` içindeki `ParametersCounter` hesaplıyor ve
  dolguyu da sayıyor.
- **Aynı liste iki sütunda: paylaşım tür eşlemesine bağlı.** İki sıradan `int` sütunda aynı liste bir kez açıldı
  ve iki `IN` aynı 10 parametreyi kullandı (7). Anahtar sütunla sıradan bir sütunda iki kez açıldı: 10 + 10 (8).
  EF Core açılan parametreleri liste parametresine göre saklıyor ve parametre, karşılaştırıldığı sütunun tür
  eşlemesini taşıyor. Bu modelde `KategoriId` ile `YazarId` aynı eşleme nesnesini paylaşıyor; `Id`'nin eşlemesi
  ayrı bir nesne ve onlara eşit sayılmıyor. 7. senaryonun ilk beklentisi 20'ydi, sonra 8. senaryonun ilk hâli 10
  bekledi; ikisi de ölçümle düştü. Beklentiler eşlemeleri ayrıca denetleyen bir tanı koşusuna göre yeniden kuruldu.
- **Modlar.** `Constant` değerleri metne yazdı: 0 parametre (11). `Parameter`, EF Core 8 ve 9'un varsayılanı:
  uzunluktan bağımsız tek JSON parametresi (12).
- **Mod, derlenmiş sorgu önbelleğinin anahtarında yok.** Aynı sorgu önce varsayılan modla çalışınca, ardından
  `Parameter` moduyla kurulan bir bağlamdaki aynı sorgu ilkinin derlenmiş hâlini kullandı: 1 yerine 10 (13). EF
  Core 10.0.16'da `RelationalCompiledQueryCacheKeyGenerator` anahtara seçeneklerden yalnızca `UseRelationalNulls` ve
  `QuerySplittingBehavior`'ı, bir de yürütme stratejisinin tamponlama bayrağını ekliyor; `RelationalOptionsExtension` de yeni bir iç servis sağlayıcı açtırmıyor
  (`GetServiceProviderHashCode` 0 döndürüyor). Aynı `DbContext` türünü iki farklı modla kullanan bir süreçte,
  bir sorgu biçimini ilk derleyen modun çevirisi geçerli oluyor. Bu yüzden 1–12. senaryoların her biri kendi
  etiketiyle (`TagWith`) ayrı bir sorgu biçimi kullanıyor.

## Çalıştır

```powershell
dotnet run --project Labs/Lab_53_CollectionParameters
```

SQL Server gerekir; bağlantı dizesi `ConnectionStrings:LabsConnection` (user-secrets ya da
`FTLABS_ConnectionStrings__LabsConnection`). Laboratuvar kendi tablosunu kurar ve bitince kaldırır.

## Neden bu sayılar sabit

Parametre sayısı listenin uzunluğundan, EF Core'un kova kurallarından ve 2.098 sınırından geliyor; zamana ya da
sunucunun yüküne bağlı değil. EF Core 10.0.16 ve SQL Server 2022 üzerinde laboratuvar 20 kez çalıştırıldı ve
20'sinde de aynı on üç sayıyı verdi.
