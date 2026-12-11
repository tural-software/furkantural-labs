# Lab_47 — Yeniden Denenen Transaction: Tek Sipariş İsteği Kaç Sipariş Yazıyor

İlgili yazı: [#47 — Yeniden Deneme Stratejisi](https://blog.furkantural.com/Home/Post/47)

Bu yazının iki laboratuvarı var. İkisi de tek bir sipariş isteğinin tabloya kaç sipariş yazdığını sayıyor ama farklı
bir soruyu cevaplıyor:

| Laboratuvar | Soru |
|---|---|
| [Lab_47_RetryOnFailure](../Lab_47_RetryOnFailure) | `EnableRetryOnFailure` neyi yeniden deniyor; elle açılmış transaction'la nasıl çakışıyor |
| **Lab_47_RetryTransaction** (bu) | Strateji içinde yeniden denenen transaction'da izleyici denemeler arasında ne taşıyor |

## İddia

Her senaryoda sipariş, `CreateExecutionStrategy()` içinde açılan bir transaction'la yazılıyor. Bağlantı her
senaryoda bir kez, üç noktadan birinde kopuyor: INSERT sunucuya ulaşmadan, commit'ten önce ya da commit tamamlandıktan
sonra yanıt dönerken. Strateji bloğu yeniden çalıştırıyor ve çağıran hiçbir senaryoda istisna görmüyor. Ölçülen şey,
isteğin anahtarıyla (`IstekAnahtari`) tabloya yazılmış sipariş satırı. Doğru cevap her zaman 1.

Yazma bloğu dört biçimde kuruluyor:

| Biçim | Kod |
|---|---|
| Blok içinde | Sipariş, yeniden denenen bloğun içinde `new` ile oluşturulup ekleniyor |
| Blok dışında | Sipariş bloktan önce ekleniyor; blok `SaveChangesAsync()` çağırıyor |
| Kabul ertelendi | Blok `SaveChangesAsync(acceptAllChangesOnSuccess: false)` çağırıyor; strateji bitince `AcceptAllChanges()` |
| Doğrulamalı | `ExecuteInTransactionAsync(db, operation, verifySucceeded)`; doğrulama anahtarla siparişi arıyor |

## Kanıt

```text
Senaryo                                                                          Sipariş  Beklenen      Süre     Bellek  Sonuç
───────────────────────────────────────────────────────────────────────────────  ───────  ─────────  ───────  ─────────  ─────
 1) Sipariş blok içinde oluşturuluyor — INSERT ulaşmadan koptu                         2  = 2         236 ms     1,7 MB  GEÇTİ
 2) Sipariş blok içinde oluşturuluyor — commit'ten önce koptu                          1  = 1          16 ms     204 KB  GEÇTİ
 3) Sipariş blok içinde oluşturuluyor — commit oldu, yanıt kayboldu                    2  = 2           3 ms     201 KB  GEÇTİ
 4) Sipariş blok dışında, SaveChanges() — INSERT ulaşmadan koptu                       1  = 1           3 ms     218 KB  GEÇTİ
 5) Sipariş blok dışında, SaveChanges() — commit'ten önce koptu                        0  = 0           2 ms     182 KB  GEÇTİ
 6) Sipariş blok dışında, SaveChanges() — commit oldu, yanıt kayboldu                  1  = 1           2 ms     182 KB  GEÇTİ
 7) SaveChanges(acceptAllChangesOnSuccess: false) — INSERT ulaşmadan koptu             1  = 1           5 ms     218 KB  GEÇTİ
 8) SaveChanges(acceptAllChangesOnSuccess: false) — commit'ten önce koptu              1  = 1           2 ms     199 KB  GEÇTİ
 9) SaveChanges(acceptAllChangesOnSuccess: false) — commit oldu, yanıt kayboldu        2  = 2           2 ms     199 KB  GEÇTİ
10) ExecuteInTransactionAsync + verifySucceeded — INSERT ulaşmadan koptu               1  = 1          12 ms     216 KB  GEÇTİ
11) ExecuteInTransactionAsync + verifySucceeded — commit'ten önce koptu                1  = 1          20 ms     304 KB  GEÇTİ
12) ExecuteInTransactionAsync + verifySucceeded — commit oldu, yanıt kayboldu          1  = 1           2 ms     194 KB  GEÇTİ
```

Aynı sonuç dört biçim × üç arıza olarak:

| Biçim | INSERT ulaşmadan | Commit'ten önce | Commit oldu, yanıt kayboldu |
|---|---|---|---|
| Blok içinde | 2 | 1 | 2 |
| Blok dışında | 1 | **0** | 1 |
| Kabul ertelendi | 1 | 1 | 2 |
| Doğrulamalı | 1 | 1 | 1 |

Okuma notları:

- **Strateji kodu yeniden çalıştırıyor, veritabanını geri sarmıyor.** Transaction geri alınınca tablo ilk denemeden
  önceki hâline dönüyor; `DbContext`'in izleyicisi dönmüyor. Her satırdaki sonuç, ilk denemenin izleyicide bıraktığı
  durumla açıklanıyor.
- **`SaveChanges` başarısız olursa** varlıklar `Added` kalıyor. **Başarılı olursa** varsayılan olarak hemen
  `Unchanged`'a çekiliyor; sonradan transaction geri alınsa da izleyici bunu bilmiyor.
- **1, blok içinde + INSERT ulaşmadan.** İlk denemenin siparişi `Added` kaldı. İkinci deneme yeni bir sipariş ekledi ve
  `SaveChanges` ikisini birden yazdı. İzleyicide 2 sipariş var.
- **2, blok içinde + commit'ten önce.** İlk sipariş yazıldı ve `Unchanged`'a çekildi, sonra transaction geri alındı.
  İkinci deneme yeni siparişi yazdı. Sonuç 1 ama izleyicide 2 sipariş var; biri veritabanında olmayan bir `Id`
  taşıyor.
- **5, blok dışında + commit'ten önce: kod başarı döndü, sipariş yok.** Sipariş `SaveChanges`'ten sonra `Unchanged`'dı;
  transaction geri alınınca satır gitti ama izleyici fark etmedi. İkinci deneme yazacak bir şey bulmadı, boş bir
  transaction'ı commit etti ve strateji başarı döndü.
- **8, kabul ertelenince commit'ten önceki kopma zararsız.** Sipariş geri alındıktan sonra da `Added`'dı; ikinci
  deneme onu yeniden yazdı.
- **9, kabul ertelemek commit sonrası kopmayı çözmüyor.** Commit kalıcıydı ama sipariş hâlâ `Added`'dı; ikinci deneme
  onu bir kez daha yazdı.
- **10–12, doğrulama yalnızca commit sırasında kopan denemeden sonra çalışıyor.** 10'da arıza commit'ten önce olduğu
  için doğrulama hiç çağrılmadı ve strateji doğrudan yeniden denedi. 11'de doğrulama siparişi bulamadı, strateji
  yeniden denedi. 12'de doğrulama siparişi buldu; strateji işlemi başarılı saydı ve bloğu ikinci kez çalıştırmadı.
- `ExecuteInTransactionAsync` transaction'ı kendisi açıp commit ediyor. Doğrulama sorgusu `AsNoTracking()` ile
  anahtara bakıyor.

## Çalıştır

```powershell
$env:FTLABS_ConnectionStrings__LabsConnection = 'Server=localhost;Database=FurkanTural_Labs;Trusted_Connection=True;Encrypt=True;TrustServerCertificate=True;'
dotnet run --project Labs\Lab_47_RetryTransaction
```

Laboratuvar kendi tablosunu (`Lab47_IslemSiparisler`) kurar ve sonunda kaldırır. Beklenti tutmazsa süreç 1 ile biter.

## Neden bu sayılar sabit

- Laboratuvar 5 kez çalıştırıldı ve her seferinde aynı sayıları verdi.
- Arıza zamana ya da yüke bağlı değil; komut ve transaction kesicileri her senaryoda belirli bir noktada tam bir kez
  tetikleniyor. Commit'ten önceki kopma `TransactionCommittingAsync`'te atılıyor ve commit hiç gönderilmiyor; commit
  sonrası kopma `TransactionCommittedAsync`'te, commit tamamlandıktan sonra atılıyor.
- Her senaryo yeni bir `IstekAnahtari` kullanıyor ve yalnızca o anahtarla yazılmış satırları sayıyor.
- Sipariş sayısının yanında laboratuvar şunları da doğruluyor; biri tutmazsa senaryo hata verir:
  - bloğun kaç kez çalıştığı: 12. senaryoda 1, diğerlerinde 2;
  - doğrulamanın kaç kez çağrıldığı: 11 ve 12'de 1, diğerlerinde 0;
  - kaç commit'in tamamlandığı;
  - iş bitince izleyicide kaç sipariş olduğu: blok içinde 2, diğer biçimlerde 1;
  - izleyicide kaydedilmemiş değişiklik kalmadığı.
