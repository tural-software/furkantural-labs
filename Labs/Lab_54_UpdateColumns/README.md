# Lab_54 — Update(): Yalnızca Başlık Değişince UPDATE Kaç Sütun Yazdı

İlgili yazı: [#54 — Update()](https://blog.furkantural.com/Home/Post/54)

Bu yazının iki laboratuvarı var. İkisi de yalnızca başlığı değişen bir satırın nasıl kaydedildiğine bakıyor ama farklı
şeyi sayıyor:

| Laboratuvar | Soru |
|---|---|
| [Lab_54_UpdateLostField](../Lab_54_UpdateLostField) | Okuma ile kaydetme arasında başka bir yoldan yapılan 10 artışın kaçı satırda kalıyor |
| **Lab_54_UpdateColumns** (bu) | Yalnızca başlık değişince UPDATE kaç sütun yazıyor |

## İddia

Laboratuvar SQL Server'da kendi `Lab54_SutunYazilari` tablosunu kuruyor ve bitince kaldırıyor. Tablonun anahtar
dışında 12 sütunu var: başlık, içerik, slug, sayaç ve sekiz denetim/silme sütunu (`CreatedAt`, `CreatedBy`,
`UpdatedAt`, `UpdatedBy`, `IsActive`, `IsDeleted`, `DeletedAt`, `DeletedBy`). Her senaryo bir satırı okuyor,
yalnızca başlığı değiştiriyor ve kaydediyor. Değişen yalnızca okuma ve yazma yolu.

Ölçülen birim "Sütun": EF Core'un gönderdiği UPDATE komutunun `SET` bölümündeki sütun sayısı. Komutu bir
`DbCommandInterceptor` yakalıyor; komut gitmediyse sayı 0. "Damga interceptor'ı" olan senaryolarda bir
`SaveChangesInterceptor`, `Modified` durumdaki her satırın `UpdatedAt` değerini yazıyor.

## Kanıt

```text
Senaryo                                                                Sütun  Beklenen      Süre     Bellek  Sonuç
────────────────────────────────────────────────────────────────────  ──────  ─────────  ───────  ─────────  ─────
1) İzlenen okuma, başlık değişti                                           1  = 1         295 ms     1,9 MB  GEÇTİ
2) İzlenen okuma, başlığa aynı değer atandı                                0  = 0           8 ms     163 KB  GEÇTİ
3) İzlemesiz okuma + Update()                                             12  = 12         13 ms     195 KB  GEÇTİ
4) İzlenen okuma + Update()                                               12  = 12          3 ms     192 KB  GEÇTİ
5) İzlemesiz okuma + Entry().State = Modified                             12  = 12          6 ms     194 KB  GEÇTİ
6) İzlemesiz okuma + Attach, yalnızca başlık IsModified                    1  = 1           6 ms     183 KB  GEÇTİ
7) İzlemesiz okuma + Update(), sayaç IsModified = false                   11  = 11          6 ms     194 KB  GEÇTİ
8) İzlemesiz okuma + Attach + CurrentValues.SetValues(form)                1  = 1          14 ms     196 KB  GEÇTİ
9) İzlenen okuma, başlık değişti, damga interceptor'ı                      2  = 2          13 ms     197 KB  GEÇTİ
10) İzlemesiz okuma + Update(), damga interceptor'ı                       12  = 12          5 ms     201 KB  GEÇTİ
11) İzlemesiz okuma + Attach, başlık IsModified, damga interceptor'ı       2  = 2           4 ms     192 KB  GEÇTİ
```

Sayının yanında laboratuvar her senaryoda en fazla bir UPDATE gittiğini ve kaydetmeden sonra satırın başlığının
beklenen değerde olduğunu denetliyor; tutmazsa senaryo istisnayla düşüyor.

## Okuma notları

- **İzlenen nesne yalnızca değişeni yazıyor.** `DetectChanges` okunan değerlerle karşılaştırıp yalnızca başlığı
  farklı buldu: 1 sütun (1). Aynı değeri yeniden atamak değişiklik sayılmadı ve UPDATE hiç gitmedi: 0 (2).
- **`Update()` ve `State = Modified` anahtar dışındaki her sütunu yazıyor.** İzlemesiz okunan nesnede de (3),
  izlenen nesnede de (4), durumu elle değiştirince de (5) 12 sütun.
- **Tek tek işaretlemek sayıyı işaret kadar tutuyor.** `Attach` + `IsModified` 1 (6); `Update()`'ten sonra tek
  sütunu işaretten çıkarmak 11 (7). İkincisi bir sütunu korur, geri kalan 11'ini yine yazar.
- **`SetValues` karşılaştırarak işaretliyor.** Formun bütün değerleri `Attach` edilmiş nesneye uygulandı; yalnızca
  farklı olan başlık işaretlendi: 1 (8).
- **Damga interceptor'ı bir sütun ekliyor, `Update()`'e eklemiyor.** Değişen satıra `UpdatedAt` yazılınca 1 sütun
  2'ye çıktı (9, 11). `Update()` ile `UpdatedAt` zaten 12 sütunun içindeydi (10).

## Çalıştır

```powershell
dotnet run --project Labs/Lab_54_UpdateColumns
```

SQL Server gerekir; bağlantı dizesi `ConnectionStrings:LabsConnection` (user-secrets ya da
`FTLABS_ConnectionStrings__LabsConnection`). Laboratuvar kendi tablosunu kurar ve bitince kaldırır.

## Neden bu sayılar sabit

Sütun sayısı yalnızca hangi özelliklerin değişmiş işaretlendiğine bağlı; zamanlama, paralellik ya da veri miktarı
yok. EF Core 10.0.16 ve SQL Server üzerinde laboratuvar 20 kez çalıştırıldı ve 20'sinde de aynı on bir sayıyı verdi.
