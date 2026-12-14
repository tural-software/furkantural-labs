# Lab_54 — Update(): Okuma ile Kaydetme Arasındaki 10 Görüntülenmenin Kaçı Satırda Kaldı

İlgili yazı: [#54 — Update()](https://blog.furkantural.com/Home/Post/54)

Bu yazının iki laboratuvarı var. İkisi de yalnızca başlığı değişen bir satırın nasıl kaydedildiğine bakıyor ama farklı
şeyi sayıyor:

| Laboratuvar | Soru |
|---|---|
| **Lab_54_UpdateLostField** (bu) | Okuma ile kaydetme arasında başka bir yoldan yapılan 10 artışın kaçı satırda kalıyor |
| [Lab_54_UpdateColumns](../Lab_54_UpdateColumns) | Yalnızca başlık değişince UPDATE kaç sütun yazıyor |

## İddia

Laboratuvar SQL Server'da kendi `Lab54_KayipYazilari` ve `Lab54_SurumluYazilar` tablolarını kuruyor ve bitince
kaldırıyor. Her satırın sayacı 100'den başlıyor. Her senaryo aynı üç adımı izliyor:

1. Bir context satırı okuyor (izlenerek ya da `AsNoTracking` ile).
2. Başka bir context aynı satırın sayacını `ExecuteUpdateAsync(s => s.SetProperty(x => x.Sayac, x => x.Sayac + 1))`
   ile 10 kez artırıyor. Bu, okurların görüntülenme sayacını artıran ucun yaptığı iş.
3. İlk context yalnızca başlığı değiştirip kaydediyor.

Değişen yalnızca 3. adımdaki yazma yolu. Ölçülen birim "Kalan artış": kaydetmeden sonra satırdaki sayaç eksi 100.
2. senaryoda artışlar okumadan önce yapılıyor; aralığın kendisini göstermek için.

## Kanıt

```text
Senaryo                                                              Kalan artış  Beklenen      Süre     Bellek  Sonuç
───────────────────────────────────────────────────────────────────  ───────────  ─────────  ───────  ─────────  ─────
1) İzlenen okuma, yalnızca başlık değişti                                     10  = 10        326 ms     2,2 MB  GEÇTİ
2) İzlemesiz okuma + Update(), artışlar okumadan önce                         10  = 10         30 ms     390 KB  GEÇTİ
3) İzlemesiz okuma + Update(), artışlar okuma ile kaydetme arasında            0  = 0          15 ms     389 KB  GEÇTİ
4) İzlemesiz okuma + Entry().State = Modified                                  0  = 0          11 ms     388 KB  GEÇTİ
5) İzlenen okuma + Update()                                                    0  = 0           9 ms     388 KB  GEÇTİ
6) İzlemesiz okuma + Attach, yalnızca başlık IsModified                       10  = 10          9 ms     380 KB  GEÇTİ
7) İzlemesiz okuma + Update(), sayaç IsModified = false                       10  = 10         12 ms     390 KB  GEÇTİ
8) İzlemesiz okuma + Attach + CurrentValues.SetValues(form)                   10  = 10         14 ms     393 KB  GEÇTİ
9) İzlemesiz okuma + ExecuteUpdateAsync, yalnızca başlık                      10  = 10         10 ms     433 KB  GEÇTİ
10) rowversion sütunu + izlemesiz okuma + Update()                            10  = 10         39 ms     898 KB  GEÇTİ
```

Sayının yanında laboratuvar şunları da denetliyor; tutmazsa senaryo istisnayla düşüyor:

- 1–9. senaryolarda kaydetmeden sonra satırın başlığı "Yeni başlık".
- 10. senaryoda `SaveChanges` `DbUpdateConcurrencyException` fırlatıyor ve başlık "Eski başlık" kalıyor.

## Okuma notları

- **`Update()` bütün sütunları yazıyor, okunan eski değerler de dahil.** Okumadan sonra yapılan 10 artış, UPDATE okunan
  sayacı (100) satıra geri yazınca silindi: 0 (3). Aynı satır aynı yolla, artışlar okumadan önce yapıldığında
  kaydedildi ve 10 artış kaldı (2). Kayıp, yazma yolunun aralığa denk gelen başka bir yazıyla birleşmesinden çıkıyor.
- **Durumu elle `Modified` yapmak aynı şey.** `Entry(y).State = EntityState.Modified` de bütün özellikleri değişmiş
  işaretliyor: 0 (4).
- **İzlenen nesnede de `Update()` çağırmak sonucu değiştirmiyor.** Okunan değerler izleyicide durduğu hâlde `Update()`
  onlara bakmadan bütün özellikleri işaretledi: 0 (5). EF Core'un kaynağında bu, "durum açıkça `Modified` yapılırsa
  bütün özellikleri değişmiş işaretle" kuralı (`InternalEntryBase.SetEntityState`).
- **Sayacı yazmayan beş yol artışları korudu.** İzlenen nesneyi değiştirip kaydetmek (1), `Attach` ile yalnızca
  başlığı işaretlemek (6), `Update()`'ten sonra sayacı işaretten çıkarmak (7), `CurrentValues.SetValues` ile formu
  uygulamak (8) ve başlığı `ExecuteUpdateAsync` ile yazmak (9). 7. senaryo sayacı korudu ama geri kalan sütunları
  yine yazdı (ikinci laboratuvarda 11 sütun). 8. senaryoda formdaki sayaç okunan değerdi; `SetValues` her değeri
  mevcut değerle karşılaştırıp yalnızca farklı olan başlığı işaretledi.
- **Sürüm sütunu kaybı bir istisnaya çeviriyor.** `rowversion` sütunu olan tabloda artışlar sürümü değiştirdi;
  `Update()`'in UPDATE'i `WHERE` koşulundaki eski sürümle satır bulamadı ve `DbUpdateConcurrencyException` fırladı.
  Artışlar kaldı (10), ama başlık da yazılmadı; çakışmayı çözmek çağıranın işi.

## Çalıştır

```powershell
dotnet run --project Labs/Lab_54_UpdateLostField
```

SQL Server gerekir; bağlantı dizesi `ConnectionStrings:LabsConnection` (user-secrets ya da
`FTLABS_ConnectionStrings__LabsConnection`). Laboratuvar kendi tablolarını kurar ve bitince kaldırır.

## Neden bu sayılar sabit

Artışlar ile kaydetme aynı iş parçacığında, sırayla çalışıyor: okuma, 10 artış, kaydetme. Aralığa denk gelen yazı
bir yarış sonucu değil, senaryonun kendisi. Kalan artış yalnızca UPDATE'in sayaç sütununu yazıp yazmamasına bağlı.
EF Core 10.0.16 ve SQL Server üzerinde laboratuvar 20 kez çalıştırıldı ve 20'sinde de aynı on sayıyı verdi.
