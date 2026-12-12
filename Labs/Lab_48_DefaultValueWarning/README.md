# Lab_48 — Veritabanı Varsayılanı: Model Kurulurken Kaç Uyarı

İlgili yazı: [#48 — Veritabanı Varsayılanı](https://blog.furkantural.com/Home/Post/48)

Bu yazının iki laboratuvarı var. Aynı yapılandırmaları iki ayrı birimle ölçüyorlar:

| Laboratuvar | Soru |
|---|---|
| [Lab_48_DefaultValueSentinel](../Lab_48_DefaultValueSentinel) | Model bir veritabanı varsayılanı bildirince, nesnedeki değer kaç satırda yazılmıyor |
| **Lab_48_DefaultValueWarning** (bu) | EF Core aynı yapılandırmalar için model kurulurken kaç uyarı veriyor |

## İddia

Lab_48_DefaultValueSentinel'deki yapılandırmalar burada yalnızca modele dönüştürülüyor; veritabanına bağlanılmıyor.
Sentinel laboratuvarının 8. ve 9. senaryoları aynı modeli kullandığı için burada tek senaryo (8). Dokuzuncu senaryo, yanlış yazan üç yapılandırmayı (2, 3 ve 6) aynı modelde topluyor. Ölçülen birim
"Uyarı": EF Core'un model doğrulamasında Warning seviyesinde yazdığı `BoolWithDefaultWarning` (20601) olayı.

## Kanıt

```text
Senaryo                                                      Uyarı  Beklenen      Süre     Bellek  Sonuç
──────────────────────────────────────────────────────────  ──────  ─────────  ───────  ─────────  ─────
1) Modelde varsayılan yok                                        0  = 0         368 ms     1,5 MB  GEÇTİ
2) Durum: HasDefaultValue(Yayinda)                               1  = 1          19 ms     776 KB  GEÇTİ
3) YorumSiniri: HasDefaultValue(50)                              0  = 0          14 ms     453 KB  GEÇTİ
4) OkunmaSayisi: HasDefaultValue(0)                              0  = 0          42 ms     287 KB  GEÇTİ
5) YorumaAcik: HasDefaultValue(true)                             0  = 0           3 ms     288 KB  GEÇTİ
6) YorumaAcik: HasDefaultValueSql("CONVERT(bit, 1)")             1  = 1           1 ms     293 KB  GEÇTİ
7) Durum: HasDefaultValue(Yayinda) + HasSentinel(Yayinda)        0  = 0           1 ms     287 KB  GEÇTİ
8) Durum: HasDefaultValue(Yayinda), nullable backing field       0  = 0           2 ms     297 KB  GEÇTİ
9) 2, 3 ve 6 aynı modelde                                        2  = 2           1 ms     300 KB  GEÇTİ
```

İki laboratuvar yan yana:

| Senaryo | Yanlış (Sentinel) | Uyarı (bu) |
|---|---|---|
| 2) `Durum`: `HasDefaultValue(Yayinda)` | 100 | 1 |
| 3) `YorumSiniri`: `HasDefaultValue(50)` | 100 | **0** |
| 6) `YorumaAcik`: `HasDefaultValueSql(...)` | 100 | 1 |
| 4, 5, 7, 8 (Sentinel'de 9 da) | 0 | 0 |

Okuma notları:

- **3, 100 satırın 100'ü yanlış ama uyarı yok.** Uyarı `Durum` (enum) ve `YorumaAcik` (`bool`) için geliyor; aynı
  mekanizmayla yanlış yazan `int` için gelmiyor. 9'da üç yapılandırma bir arada; 2 uyarı var ve ikisi `Durum` ile
  `YorumaAcik`'i gösteriyor.
- 2'deki uyarının metni, laboratuvarın tanı kopyasında EF Core günlüğünden alındı:

  ```text
  The 'YaziDurumu' property 'Durum' on entity type 'Yazi' is configured with a database-generated default, but has
  no configured sentinel value. The database-generated default will always be used for inserts when the property
  has the value 'Taslak', since this is the CLR default for the 'YaziDurumu' type. Consider using a nullable type,
  using a nullable backing field, or setting the sentinel value for the property to ensure the database default is
  used when, and only when, appropriate. See https://aka.ms/efcore-docs-default-values for more information.
  ```

- 5'te uyarı yok, çünkü sorun da yok: EF Core sentinel'i `true` yaptı. 4'te bildirilen varsayılan CLR varsayılanına
  eşit. 7'de sentinel elle, 8'de nullable alanla ayarlandı.
- **Uyarıyı hataya çevirmek 3'ü yakalamıyor.** Laboratuvar tablodan sonra modelleri bir kez daha kuruyor; bu kez
  `ConfigureWarnings(w => w.Throw(RelationalEventId.BoolWithDefaultWarning))` açık:
  - 2'nin ve 6'nın modeli kurulamıyor ve `InvalidOperationException` fırlıyor;
  - 3'ün modeli sorunsuz kuruluyor.
- **Varsayılan, modelden üretilen şemada kalıyor.** Laboratuvar `Database.GenerateCreateScript()` ile modelden
  CREATE TABLE betiği üretiyor:
  - 1'in betiğinde hiç DEFAULT yok;
  - 2, 7 ve 8'in betiğinde `[Durum] int NOT NULL DEFAULT 1,` var. Sentinel'i elle ayarlamak (7) ya da nullable alan
    (8) varsayılanı modelden ve şemadan düşürmüyor.

## Çalıştır

```powershell
dotnet run --project Labs\Lab_48_DefaultValueWarning
```

Laboratuvar veritabanına bağlanmaz; bağlantı dizesi gerekmez. Beklenti tutmazsa süreç 1 ile biter.

## Neden bu sayılar sabit

- Laboratuvar 5 kez çalıştırıldı ve her seferinde aynı sayıları verdi.
- Uyarılar model doğrulamasında, model ilk kez kurulurken bir kez yazılıyor. Her yapılandırmanın modeli ayrı
  kuruluyor: `IModelCacheKeyFactory` yapılandırmayı model önbelleğinin anahtarına katıyor. Bütün senaryolar tek bir
  `DbContextOptions` örneğini ve tek bir `LogTo` dinleyicisini paylaşıyor.
- Uyarı sayısının yanında laboratuvar şunları da doğruluyor; biri tutmazsa senaryo hata verir:
  - `BoolWithDefaultWarning` dışında hiçbir Warning olayı yazılmadığı;
  - her uyarının hangi özelliği gösterdiği: 2'de `Durum`, 6'da `YorumaAcik`, 9'da ikisi;
  - uyarı hataya çevrilince 2'nin ve 6'nın modelinin kurulamadığı, 3'ün modelinin kurulduğu;
  - modelden üretilen şema betiğinde DEFAULT'ların yukarıdaki gibi durduğu.
