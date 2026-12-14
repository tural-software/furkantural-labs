# Lab_52 — SaveChanges Gruplaması: 100 Satırı Yazmak İçin Veritabanına Kaç Komut Gitti

İlgili yazı: [#52 — SaveChanges Gruplaması](https://blog.furkantural.com/Home/Post/52)

Bu yazının iki laboratuvarı var. İkisi de EF Core'un `SaveChanges`'i nasıl komutlara böldüğüne bakıyor ama farklı
şeyi sayıyor:

| Laboratuvar | Soru |
|---|---|
| **Lab_52_SaveChangesBatches** (bu) | 100 satırı yazmak için veritabanına kaç komut gidiyor |
| [Lab_52_SaveChangesFailure](../Lab_52_SaveChangesFailure) | 100 satırın 58.'si reddedilince tabloda kaç satır kalıyor |

## İddia

Laboratuvar SQL Server'da kendi üç tablosunu kuruyor ve bitince kaldırıyor; tohum verisine dokunmuyor:

- `Lab52_Siparisler`: kimlik sütunu ve 4 yazılan sütun (`Parti`, `Musteri`, `Tutar`, `Durum`).
- `Lab52_Kalemler`: siparişe yabancı anahtarla bağlı; 3 yazılan sütun (`SiparisId`, `Urun`, `Adet`).
- `Lab52_GenisSatirlar`: kimlik sütunu ve 31 yazılan sütun (`Parti`, `A01`…`A30`).

Her senaryo 100 satır ekliyor ya da 100 satırı güncelliyor. Değişen yalnızca `SaveChanges`'in çağrılış biçimi ve
`UseSqlServer(…, o => o.MaxBatchSize(…))` ayarı. Bir `DbCommandInterceptor` yazma sırasında bu tablolara giden her
komutu ve komutun parametre sayısını kaydediyor. Ölçülen birim "Komut": yazma sırasında veritabanına giden komut.

## Kanıt

```text
Senaryo                                                                   Komut  Beklenen      Süre     Bellek  Sonuç
───────────────────────────────────────────────────────────────────────  ──────  ─────────  ───────  ─────────  ─────
1) Her satırdan sonra SaveChanges                                           100  = 100       254 ms     6,8 MB  GEÇTİ
2) 100 satır, tek SaveChanges                                                 3  = 3          37 ms     1,1 MB  GEÇTİ
3) 100 satır, tek SaveChanges, MaxBatchSize(1000)                             1  = 1          22 ms     1,1 MB  GEÇTİ
4) 31 sütunlu 100 satır, tek SaveChanges                                      3  = 3         224 ms     4,8 MB  GEÇTİ
5) 31 sütunlu 100 satır, tek SaveChanges, MaxBatchSize(1000)                  2  = 2         351 ms     3,3 MB  GEÇTİ
6) 100 sipariş + her birine 1 kalem, tek SaveChanges                          6  = 6          53 ms     2,5 MB  GEÇTİ
7) 100 izlenen siparişte tek sütun değişti, tek SaveChanges                   3  = 3          54 ms     2,1 MB  GEÇTİ
8) 31 sütunlu 100 izlenen satırda tek sütun değişti, MaxBatchSize(1000)       1  = 1         193 ms     4,5 MB  GEÇTİ
9) 31 sütunlu 100 izlenmeyen satır, UpdateRange, MaxBatchSize(1000)           2  = 2         553 ms     6,9 MB  GEÇTİ
```

Sayının yanında laboratuvar her komutun parametre sayısını da denetliyor; dizi tutmazsa senaryo istisnayla düşüyor.
Ayrıca her senaryodan sonra tabloda 100 satırın (6'da 100 kalemin de) yazıldığını ya da güncellendiğini sayıyor.

| Senaryo | Komutların parametre sayıları | Hesap |
|---|---|---|
| 1 | 100 × 4 | satır başına bir komut |
| 2 | 168, 168, 64 | 42 × 4, 42 × 4, 16 × 4 |
| 3 | 400 | 100 × 4 |
| 4 | 1.302, 1.302, 496 | 42 × 31, 42 × 31, 16 × 31 |
| 5 | 2.077, 1.023 | 67 × 31, 33 × 31 |
| 6 | 168, 168, 64, 126, 126, 48 | önce siparişler (4 sütun), sonra kalemler (3 sütun) |
| 7 | 84, 84, 32 | satır başına değişen sütun + anahtar = 2 |
| 8 | 200 | 100 × 2 |
| 9 | 2.080, 1.120 | satır başına 31 sütun + anahtar = 32; 65 × 32, 35 × 32 |

## Okuma notları

- **Tek `SaveChanges` 100 satırı tek komutta göndermiyor.** SQL Server sağlayıcısının varsayılan grup sınırı 42
  komut (`SqlServerModificationCommandBatchFactory.DefaultMaxBatchSize`). 100 satır 42 + 42 + 16 olarak 3 komutta
  gitti (2). Her satırdan sonra `SaveChanges` çağrılınca 100 komut gitti (1).
- **`MaxBatchSize` bir üst sınır, garanti değil.** Sınır 1.000'e çekilince dar satırlar tek komuta sığdı (3). Geniş
  satırlarda bir sınır daha devreye girdi: SQL Server bir komutta en çok 2.100 parametre kabul ediyor, EF Core grubu
  2.098 parametrede kesiyor (`SqlServerModificationCommandBatch.MaxParameterCount`). 31 sütunlu satırlarda 67 satır
  2.077 parametre ediyor, 68. satır sınırı aşıyor; 100 satır 2 komutta gitti (5). Varsayılan sınırda 42 satır 1.302
  parametreyle bu sınırın altında kaldığı için geniş satır komut sayısını değiştirmedi (4).
- **Bağımlı satırlar ayrı bir komut kümesine düşüyor.** Kalemler siparişin veritabanında üretilen `Id`'sine bağlı;
  EF Core önce siparişleri, sonra kalemleri yazdı ve iki küme ayrı gruplandı: 3 + 3 = 6 komut (6).
- **Güncellemede komut başına parametreyi değişen sütunlar belirliyor.** İzlenen satırda yalnızca değişen sütun
  yazıldı: satır başına 2 parametre (7, 8). İzlenmeyen nesneler `UpdateRange` ile eklenince bütün sütunlar
  değişmiş sayıldı: satır başına 32 parametre ve aynı 100 güncelleme, sınır 1.000 iken 1 yerine 2 komut (9).
- **En küçük grup sınırı 1.** EF Core 10'da `MinBatchSize`'ın varsayılanı 1 (`CommandBatchPreparer`); SQL Server
  sağlayıcısı bunu değiştirmiyor. Bu laboratuvar 100'den az satırlık bir `SaveChanges` ölçmedi; ikinci laboratuvarın
  5. senaryosunda 25 satırlık her `SaveChanges` tek komutta gitti.

## Çalıştır

```powershell
dotnet run --project Labs/Lab_52_SaveChangesBatches
```

SQL Server gerekir; bağlantı dizesi `ConnectionStrings:LabsConnection` (user-secrets ya da
`FTLABS_ConnectionStrings__LabsConnection`). Laboratuvar kendi tablolarını kurar ve bitince kaldırır.

## Neden bu sayılar sabit

Komut sayısı EF Core'un gruplama kurallarından geliyor: grup sınırı, parametre sınırı ve bağımlılık sırası. Bunlar
satır sayısına ve sütun sayısına bağlı, zamana ya da sunucunun yüküne bağlı değil. EF Core 10.0.16 ve SQL Server
üzerinde laboratuvar 20 kez çalıştırıldı ve 20'sinde de aynı dokuz sayıyı verdi.
