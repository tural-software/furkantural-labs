# Lab_47 — Yeniden Deneme: Tek Sipariş İsteği Kaç Sipariş Yazıyor

İlgili yazı: [#47 — Yeniden Deneme Stratejisi](https://blog.furkantural.com/Home/Post/47)

Bu yazının iki laboratuvarı var. İkisi de tek bir sipariş isteğinin tabloya kaç sipariş yazdığını sayıyor ama farklı
bir soruyu cevaplıyor:

| Laboratuvar | Soru |
|---|---|
| **Lab_47_RetryOnFailure** (bu) | `EnableRetryOnFailure` neyi yeniden deniyor; elle açılmış transaction'la nasıl çakışıyor |
| [Lab_47_RetryTransaction](../Lab_47_RetryTransaction) | Strateji içinde yeniden denenen transaction'da izleyici denemeler arasında ne taşıyor |

## İddia

Her senaryo tek bir sipariş isteği gönderiyor ve bağlantıyı bir kez koparıyor. Kopma iki yerden birinde oluyor:
INSERT sunucuya ulaşmadan ya da sunucu INSERT'i çalıştırdıktan sonra, yanıt istemciye dönerken. Yeniden deneme
`EnableRetryOnFailure` ile açılıyor. Ölçülen şey, isteğin anahtarıyla (`IstekAnahtari`) tabloya yazılmış sipariş
satırı. Doğru cevap her zaman 1; 0 sipariş kaybı, 2 çift sipariş demek.

## Kanıt

```text
Senaryo                                                                        Sipariş  Beklenen      Süre     Bellek  Sonuç
─────────────────────────────────────────────────────────────────────────────  ───────  ─────────  ───────  ─────────  ─────
1) Yeniden deneme yok — INSERT sunucuya ulaşmadan koptu                              0  = 0         204 ms     1,5 MB  GEÇTİ
2) Yeniden deneme yok — sunucu yazdı, yanıt kayboldu                                 1  = 1          13 ms     184 KB  GEÇTİ
3) EnableRetryOnFailure — tek SaveChanges, INSERT ulaşmadan koptu                    1  = 1          24 ms     297 KB  GEÇTİ
4) EnableRetryOnFailure — tek SaveChanges, sunucu yazdı, yanıt kayboldu              2  = 2          10 ms     200 KB  GEÇTİ
5) EnableRetryOnFailure — sipariş + 3 kalem tek SaveChanges, yanıt kayboldu          1  = 1          52 ms     554 KB  GEÇTİ
6) EnableRetryOnFailure + BeginTransactionAsync — arıza yok                          0  = 0           3 ms     170 KB  GEÇTİ
7) CreateExecutionStrategy().ExecuteAsync içinde transaction — yanıt kayboldu        1  = 1          17 ms     229 KB  GEÇTİ
8) EnableRetryOnFailure + BeginTransactionAsync — önce sorgu, arıza yok              0  = 0          11 ms     245 KB  GEÇTİ
```

Okuma notları:

- **Arıza nasıl enjekte ediliyor.** `SqlException`'ın açık bir kurucusu yok; laboratuvar bunun yerine
  `TimeoutException` fırlatıyor. EF Core'un SQL Server stratejisi `TimeoutException`'ı, geçici sayılan `SqlException`
  numaralarıyla aynı şekilde geçici hata kabul ediyor. "INSERT ulaşmadan" kopma, komut kesicisinin
  `ReaderExecutingAsync` adımında, komut gönderilmeden atılıyor. "Yanıt kayboldu" kopması `ReaderExecutedAsync`
  adımında, sunucu komutu çalıştırdıktan sonra atılıyor. İkisi de her senaryoda yalnızca bir kez tetikleniyor.
- **EF Core tek siparişi tek komutla yazıyor:**

  ```sql
  SET IMPLICIT_TRANSACTIONS OFF;
  SET NOCOUNT ON;
  INSERT INTO [Lab47_DenemeSiparisler] ([IstekAnahtari], [Tutar])
  OUTPUT INSERTED.[Id]
  VALUES (@p0, @p1);
  ```

  Bu kayıtta transaction açılmıyor (1–4. senaryolarda başlayan transaction sayısı 0). Tek komut zaten bölünmez;
  EF Core 7'den beri gereksiz transaction açılmıyor.

  Kalemler ikinci bir komutla gidiyor; EF Core günlüğünden alınan metin:

  ```sql
  SET IMPLICIT_TRANSACTIONS OFF;
  SET NOCOUNT ON;
  MERGE [Lab47_DenemeKalemler] USING (
  VALUES (@p2, @p3, @p4, 0),
  (@p5, @p6, @p7, 1),
  (@p8, @p9, @p10, 2)) AS i ([Adet], [SiparisId], [Urun], _Position) ON 1=0
  WHEN NOT MATCHED THEN
  INSERT ([Adet], [SiparisId], [Urun])
  VALUES (i.[Adet], i.[SiparisId], i.[Urun])
  OUTPUT INSERTED.[Id], i._Position;
  ```

  Günlük laboratuvarın kendisinde açık değil; SQL metinleri ve istisna mesajları, aynı kodun `LogTo` eklenmiş bir
  kopyasıyla yalnızca tanı için alındı.
- **1 ve 2, yeniden deneme yokken.** Çağırana iki senaryoda da aynı istisna ulaştı:
  `InvalidOperationException: An exception has been raised that is likely due to a transient failure. Consider
  enabling transient error resiliency by adding 'EnableRetryOnFailure' to the 'UseSqlServer' call.` İçinde
  `DbUpdateException`, onun içinde `TimeoutException` var. 1'de sipariş yok; 2'de sipariş yazılmış. Kullanıcı ikisinde
  de hata gördü ve hangisinde olduğunu bilmiyor.
- **3 ve 4, yeniden deneme açıkken aynı iki arıza.** Strateji iki senaryoda da `SaveChanges`'i bir kez daha çalıştırdı
  (INSERT iki kez gönderildi) ve çağıran istisna görmedi. 3'te ilk INSERT hiç çalışmamıştı, sonuç 1. 4'te ilk INSERT
  kendi başına kalıcı olmuştu; strateji bunu bilemedi ve ikinci siparişi yazdı.
- **5, aynı arıza birden çok komutta.** Sipariş ve 3 kalem iki komutla yazılıyor: önce siparişin `INSERT`'i, sonra
  kalemlerin `MERGE`'ü. Birden çok komut olduğu için EF Core her denemede kendi transaction'ını açtı (toplam 2) ve
  kopma ilk denemenin transaction'ını geri aldı. Çift kayıt tek komutluk kaydın özelliği.
- **6, elle açılmış transaction.** Arıza enjekte edilmedi. `BeginTransactionAsync` çalıştı (1 transaction başladı)
  ama ilk `SaveChanges` şu istisnayla durdu ve INSERT hiç gönderilmedi: `The configured execution strategy
  'SqlServerRetryingExecutionStrategy' does not support user-initiated transactions. Use the execution strategy
  returned by 'DbContext.Database.CreateExecutionStrategy()' to execute all the operations in the transaction as a
  retriable unit.`
- **7, transaction stratejinin içinde.** 4'ün arızası bu kez transaction içinde oldu; ilk deneme geri alındı ve bütün
  blok yeniden çalıştı. Sipariş blok dışında eklendiği için ikinci deneme aynı siparişi yazdı. Bu düzenin hangi
  arızada bozulduğu [Lab_47_RetryTransaction](../Lab_47_RetryTransaction)'da.
- **8, ret ilk sorguda geliyor.** Transaction'dan sonraki ilk iş, siparişin daha önce yazılıp yazılmadığını soran
  bir `AnyAsync`. Ret o sorguda geldi; sorgu da INSERT de veritabanına gönderilmedi. Yeniden deneme açıkken sorgular
  da stratejiden geçiyor; elle açılmış transaction yalnızca `SaveChanges`'te değil, içindeki ilk sorguda da reddediliyor.

## Çalıştır

```powershell
$env:FTLABS_ConnectionStrings__LabsConnection = 'Server=localhost;Database=FurkanTural_Labs;Trusted_Connection=True;Encrypt=True;TrustServerCertificate=True;'
dotnet run --project Labs\Lab_47_RetryOnFailure
```

Laboratuvar kendi tablolarını (`Lab47_DenemeSiparisler`, `Lab47_DenemeKalemler`) kurar ve sonunda kaldırır. Beklenti
tutmazsa süreç 1 ile biter.

## Neden bu sayılar sabit

- Laboratuvar 5 kez çalıştırıldı ve her seferinde aynı sayıları verdi.
- Arıza zamana ya da yüke bağlı değil; komut kesicisi her senaryoda belirli bir noktada tam bir kez tetikleniyor.
- Her senaryo yeni bir `IstekAnahtari` kullanıyor ve yalnızca o anahtarla yazılmış satırları sayıyor; senaryolar
  birbirinin sayısını etkilemiyor.
- Sipariş sayısının yanında laboratuvar şunları da doğruluyor; biri tutmazsa senaryo hata verir:
  - çağırana istisnanın ulaşıp ulaşmadığı ve türü;
  - sipariş INSERT'inin kaç kez gönderildiği: 1, 1, 2, 2, 2, 0, 2, 0;
  - kaç transaction başladığı: 0, 0, 0, 0, 2, 1, 2, 1;
  - sipariş tablosuna hiçbir sorgu gönderilmediği. Komut kesicisi tabloya giden `SELECT`'i sayıyor; aynı sorgu
    yeniden denemesiz bir transaction'da çalıştırılınca sayaç 1 oluyor (yalnızca tanı için denendi).
- Yeniden deneme gecikmesi en fazla 50 ms'ye ayarlı; ilk yeniden deneme EF Core'da gecikmesiz yapılıyor. Süre
  sütunu sonucu etkilemiyor.
