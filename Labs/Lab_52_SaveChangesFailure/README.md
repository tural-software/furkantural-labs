# Lab_52 — SaveChanges ve Hata: 100 Satırın 58.'si Reddedildi, Tabloda Kaç Satır Kaldı

İlgili yazı: [#52 — SaveChanges Gruplaması](https://blog.furkantural.com/Home/Post/52)

Bu yazının iki laboratuvarı var. İkisi de EF Core'un `SaveChanges`'i nasıl komutlara böldüğüne bakıyor ama farklı
şeyi sayıyor:

| Laboratuvar | Soru |
|---|---|
| [Lab_52_SaveChangesBatches](../Lab_52_SaveChangesBatches) | 100 satırı yazmak için veritabanına kaç komut gidiyor |
| **Lab_52_SaveChangesFailure** (bu) | 100 satırın 58.'si reddedilince tabloda kaç satır kalıyor |

## İddia

Laboratuvar SQL Server'da kendi `Lab52_Kayitlar` tablosunu kuruyor ve bitince kaldırıyor. `Kod` sütununda benzersiz
bir indeks var. Her senaryo 100 satır yazıyor (`Deger` 1…100); yazmadan önce 58. satırın koduyla başka bir satır
tabloya konuyor, bu yüzden 58. satırın INSERT'i benzersiz indeks ihlaliyle (SQL Server hata 2601) reddediliyor.
Değişen yalnızca `SaveChanges`'in çağrılış biçimi. Ölçülen birim "Kalan": yazma bittikten sonra tabloda kalan satır.

## Kanıt

```text
Senaryo                                                                         Kalan  Beklenen      Süre     Bellek  Sonuç
─────────────────────────────────────────────────────────────────────────────  ──────  ─────────  ───────  ─────────  ─────
1) Her satırdan sonra SaveChanges, hatada dur                                      57  = 57        219 ms     2,9 MB  GEÇTİ
2) Her satırdan sonra SaveChanges, hatayı yakala ve devam et                       57  = 57        186 ms     9,2 MB  GEÇTİ
3) Her satırdan sonra SaveChanges, hatada satırı izlemeden çıkar ve devam et       99  = 99         58 ms     3,8 MB  GEÇTİ
4) 100 satır, tek SaveChanges                                                       0  = 0           8 ms     861 KB  GEÇTİ
5) 25'lik parçalar, her parçadan sonra SaveChanges, hatada dur                     50  = 50          9 ms     824 KB  GEÇTİ
6) 100 satır, tek SaveChanges, AutoTransactionBehavior.Never                       42  = 42          7 ms     866 KB  GEÇTİ
7) 100 satır, tek SaveChanges, AutoTransactionBehavior.Never, MaxBatchSize(1)      57  = 57         18 ms     1,2 MB  GEÇTİ
```

Sayının yanında laboratuvar şunları da denetliyor; tutmazsa senaryo istisnayla düşüyor. Komut ve transaction'ı iki
interceptor sayıyor; kalan satırlar `Deger` sütunundan okunuyor. "İstisnadaki satır", son `DbUpdateException`'ın
`Entries` sayısı; "İzleyicide `Added`", yazma bittikten sonra aynı context'te `Added` durumunda kalan satır.

| Senaryo | Düşen `SaveChanges` | Giden komut | Açılan transaction | Kalan satırlar | İstisnadaki satır | İzleyicide `Added` |
|---|---|---|---|---|---|---|
| 1 | 1 | 58 | 0 | 1–57 | 1 | 1 |
| 2 | 43 | 100 | 1 | 1–57 | 42 | 43 |
| 3 | 1 | 100 | 0 | 58 dışındaki 99 satır | 1 | 0 |
| 4 | 1 | 2 | 1 | yok | 42 | 100 |
| 5 | 1 | 3 | 0 | 1–50 | 25 | 25 |
| 6 | 1 | 2 | 0 | 1–42 | 42 | 100 |
| 7 | 1 | 58 | 0 | 1–57 | 1 | 100 |

Her düşen `SaveChanges`'in iç istisnası `SqlException` ve hata numarası 2601.

## Okuma notları

- **Tek `SaveChanges` ya hep ya hiç.** 100 satır 3 komuta bölünüyor (ilk laboratuvarın 2. senaryosu). EF Core
  birden fazla komut göndereceği için bir transaction açtı; 43–84'ü taşıyan ikinci komut düşünce birincinin
  yazdığı 42 satır da geri alındı ve üçüncü komut hiç gitmedi: 0 satır (4).
- **Tek deyimlik `SaveChanges` transaction açmıyor.** 1., 3. ve 5. senaryolarda her `SaveChanges` tek bir deyimdi
  ve açılan transaction 0 (6. ve 7.'de transaction'ı ayar kapattı). Deyimin kendisi atomik: EF Core aynı tabloya
  giden ardışık INSERT'leri tek bir deyimde birleştiriyor (`SqlServerModificationCommandBatch`), bu yüzden 58. satır
  25 satırlık parçanın tamamını düşürdü ve önceki iki parça kaldı: 50 (5).
- **Hatayı yakalayıp aynı context'le devam etmek sonrakileri de düşürüyor.** Reddedilen satır değişiklik
  izleyicisinde `Added` olarak kaldı ve sonraki her `SaveChanges` onu yeniden gönderdi. 58'den sonraki 43 çağrının
  43'ü düştü; 59–100 arasındaki 42 satırın hiçbiri yazılmadı (2). Son çağrıda bekleyen 43 satır iki komuta bölündüğü
  için bir transaction açıldı. Reddedilen satır izleyiciden çıkarılınca (3) 99 satır yazıldı.
- **Transaction kapatılınca kalan satırı grup sınırı belirliyor.** `AutoTransactionBehavior.Never` ile ilk komutun
  42 satırı kalıcı oldu; ikinci komut 43–84'ü tek bir deyimde taşıdığı için bütünüyle reddedildi: 42 (6). Aynı ayar
  `MaxBatchSize(1)` ile her satırı ayrı komuta koyunca 57 kaldı (7).
- **İstisna reddedilen satırı değil, düşen grubu gösteriyor.** `DbUpdateException.Entries` düşen komutun bütün
  satırlarını taşıdı: 4. ve 6. senaryoda 43–84 arasındaki 42 satır, 5.'de 25 satırlık parça. Reddedilen satırı
  tek başına gösteren yalnız tek satırlık komutlar oldu (1, 3, 7). Çok satırlı bir kayıtta istisnadan "hangi satır
  reddedildi" sorusunun cevabı çıkmıyor.
- **Düşen `SaveChanges` tabloya yazılanları da `Added` bırakıyor.** 6. ve 7. senaryoda tabloya 42 ve 57 satır yazıldı,
  ama izleyicideki 100 satırın 100'ü `Added` kaldı. Aynı context'le yeniden kaydetmek, yazılmış satırları ikinci kez
  gönderir.

## Çalıştır

```powershell
dotnet run --project Labs/Lab_52_SaveChangesFailure
```

SQL Server gerekir; bağlantı dizesi `ConnectionStrings:LabsConnection` (user-secrets ya da
`FTLABS_ConnectionStrings__LabsConnection`). Laboratuvar kendi tablosunu kurar ve bitince kaldırır.

## Neden bu sayılar sabit

Reddedilen satırın yeri sabit (58.) ve grup sınırı 42. Hangi satırların aynı komutta, hangi komutların aynı
transaction'da gittiği bu iki sayıdan ve çağrılış biçiminden çıkıyor; zamanlama ya da paralellik yok. EF Core 10.0.16
ve SQL Server üzerinde laboratuvar 20 kez çalıştırıldı ve 20'sinde de aynı yedi sayıyı verdi.
