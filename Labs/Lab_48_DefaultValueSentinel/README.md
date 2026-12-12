# Lab_48 — Veritabanı Varsayılanı: 100 Yazıdan Kaçı Atanan Değerle Yazılmadı

İlgili yazı: [#48 — Veritabanı Varsayılanı](https://blog.furkantural.com/Home/Post/48)

Bu yazının iki laboratuvarı var. Aynı yapılandırmaları iki ayrı birimle ölçüyorlar:

| Laboratuvar | Soru |
|---|---|
| **Lab_48_DefaultValueSentinel** (bu) | Model bir veritabanı varsayılanı bildirince, atanan değer kaç satırda yazılmıyor |
| [Lab_48_DefaultValueWarning](../Lab_48_DefaultValueWarning) | EF Core aynı yapılandırmalar için model kurulurken kaç uyarı veriyor |

## İddia

Laboratuvar tabloyu (`Lab48_Yazilar`) SQL ile kendisi kuruyor; tabloda dört DEFAULT kısıtı var:

| Sütun | Tür | Tablodaki DEFAULT | Atanan değer |
|---|---|---|---|
| `Durum` | `int` (enum `YaziDurumu`: `Taslak = 0`, `Yayinda = 1`) | `1` (Yayinda) | `Taslak` |
| `YorumSiniri` | `int` | `50` | `0` |
| `OkunmaSayisi` | `int` | `0` | `0` |
| `YorumaAcik` | `bit` | `CONVERT(bit, 1)` | `false` |

Her senaryo aynı tabloya 100 yazıyı tek `SaveChanges` ile ekliyor ve her satıra sağdaki değerleri atıyor. Senaryolar
arasında değişen tek şey, EF Core modelinde hangi özelliğe nasıl varsayılan bildirildiği. Ölçülen birim "Yanlış":
en az bir değeri atanandan farklı saklanan satır. Doğru cevap her zaman 0.

## Kanıt

```text
Senaryo                                                     Yanlış  Beklenen      Süre     Bellek  Sonuç
──────────────────────────────────────────────────────────  ──────  ─────────  ───────  ─────────  ─────
1) Modelde varsayılan yok — DEFAULT yalnızca tabloda             0  = 0         189 ms     2,4 MB  GEÇTİ
2) Durum: HasDefaultValue(Yayinda)                             100  = 100        37 ms     1,8 MB  GEÇTİ
3) YorumSiniri: HasDefaultValue(50)                            100  = 100        28 ms     1,8 MB  GEÇTİ
4) OkunmaSayisi: HasDefaultValue(0)                              0  = 0          28 ms     1,8 MB  GEÇTİ
5) YorumaAcik: HasDefaultValue(true)                             0  = 0          26 ms     1,8 MB  GEÇTİ
6) YorumaAcik: HasDefaultValueSql("CONVERT(bit, 1)")           100  = 100        29 ms     1,8 MB  GEÇTİ
7) Durum: HasDefaultValue(Yayinda) + HasSentinel(Yayinda)        0  = 0          20 ms     1,8 MB  GEÇTİ
8) Durum: HasDefaultValue(Yayinda), nullable backing field       0  = 0          21 ms     1,8 MB  GEÇTİ
```

Her senaryoda laboratuvar şunları da ölçüyor:

| Senaryo | Sentinel | INSERT'te olmayan sütun |
|---|---|---|
| 1 | — | yok |
| 2 | `Taslak` | `Durum` |
| 3 | `0` | `YorumSiniri` |
| 4 | `0` | `OkunmaSayisi` |
| 5 | `true` | yok |
| 6 | `false` | `YorumaAcik` |
| 7 | `Yayinda` | yok |
| 8 | `null` | yok |

Okuma notları:

- **Sentinel, EF Core'un "bu özelliğe değer atanmamış" saydığı değer.** Bir özelliğe veritabanı varsayılanı
  bildirilince EF Core onu `ValueGenerated.OnAdd` sayıyor. Eklenen nesnedeki değer sentinel'e eşitse sütunu INSERT'e
  hiç koymuyor ve değeri veritabanının üretmesini bekliyor. Sentinel'in varsayılanı, türün CLR varsayılanı: enum'da
  0 değerli üye (`Taslak`), `int`'te `0`, `bool`'da `false`.
- **2, `Taslak` atandı, `Yayinda` yazıldı.** Laboratuvarın tanı kopyasından alınan EF Core komutu; sütun listesinde
  `Durum` yok, `OUTPUT` onu geri okuyor:

  ```sql
  MERGE [Lab48_Yazilar] USING (
  VALUES (@p0, @p1, @p2, @p3, @p4, 0),
  ...
  WHEN NOT MATCHED THEN
  INSERT ([Baslik], [OkunmaSayisi], [Parti], [YorumSiniri], [YorumaAcik])
  VALUES (i.[Baslik], i.[OkunmaSayisi], i.[Parti], i.[YorumSiniri], i.[YorumaAcik])
  OUTPUT INSERTED.[Id], INSERTED.[Durum], i._Position;
  ```

  EF Core geri okuduğu `Yayinda` değerini nesnelere de yazdı. `SaveChanges`'ten sonra bellekteki 100 nesnenin 100'ü
  `Yayinda` gösteriyor; çağıranın elinde yanlışı fark ettirecek bir değer kalmıyor.
- **3, aynı mekanizma `int`'te.** `0` sentinel'e eşit; yorum sınırı 0 atanan 100 yazı 50 sınırla kaydedildi.
- **4, sütun atlandı ama sonuç doğru.** `OkunmaSayisi` de INSERT'e girmedi. Tablonun varsayılanı da `0` olduğu için
  atanan değer yazıldı. Bildirilen varsayılan CLR varsayılanına eşitse atlanan sütun zarar vermiyor.
- **5, `bool` + `HasDefaultValue(true)` güvenli.** EF Core `bool` için sentinel'i bildirilen varsayılana, `true`'ya
  çekti. `false` sentinel olmadığı için gönderildi:

  ```sql
  INSERT ([Baslik], [Durum], [OkunmaSayisi], [Parti], [YorumSiniri], [YorumaAcik])
  ```

- **6, aynı `bool` varsayılanı SQL ifadesiyle yazılınca tuzak geri geliyor.** `HasDefaultValueSql`'de değer bir SQL
  ifadesi; sentinel CLR varsayılanı `false`'ta kaldı. Yorumları kapatılan 100 yazının 100'ü yoruma açık kaydedildi.
- **7 ve 8, iki çıkış yolu.**
  - `HasSentinel(Yayinda)` ile `Taslak` artık "atanmamış" sayılmıyor ve gönderiliyor. 5'te EF Core'un `bool` için
    kendiliğinden yaptığı da bu.
  - Nullable backing field'da (`YaziDurumu? _durum`) sentinel `null`. Atanmamış alan `null` kalıyor; `Taslak`
    atanınca alan doluyor ve değer gönderiliyor.
- 1'de modelde varsayılan yok; EF Core dört sütunu da her satırda gönderdi ve tablodaki DEFAULT'lar hiç devreye
  girmedi.

## Çalıştır

```powershell
$env:FTLABS_ConnectionStrings__LabsConnection = 'Server=localhost;Database=FurkanTural_Labs;Trusted_Connection=True;Encrypt=True;TrustServerCertificate=True;'
dotnet run --project Labs\Lab_48_DefaultValueSentinel
```

Laboratuvar kendi tablosunu (`Lab48_Yazilar`) kurar ve sonunda kaldırır. Beklenti tutmazsa süreç 1 ile biter.

## Neden bu sayılar sabit

- Laboratuvar 5 kez çalıştırıldı ve her seferinde aynı sayıları verdi.
- Sonuç zamana ya da yüke bağlı değil. Bir sütunun INSERT'e girip girmediğine model karar veriyor, değeri de tablonun
  DEFAULT kısıtı belirliyor.
- Her senaryo yeni bir `Parti` anahtarı kullanıyor ve yalnızca o anahtarla yazılmış satırları sayıyor. Her senaryonun
  modeli ayrı kuruluyor: `IModelCacheKeyFactory` yapılandırmayı model önbelleğinin anahtarına katıyor.
- Yanlış sayısının yanında laboratuvar şunları da doğruluyor; biri tutmazsa senaryo hata verir:
  - tabloya tam 100 satır yazıldığı;
  - her özelliğin `ValueGenerated` değeri: varsayılan bildirilen özellikte `OnAdd`, ötekilerde `Never`;
  - varsayılan bildirilen özelliğin sentinel'i (yukarıdaki tablo);
  - yakalanan her INSERT komutunun sütun listesinde hangi sütunun olmadığı (yukarıdaki tablo);
  - `SaveChanges`'ten sonra bellekteki nesnelerde yanlış değer taşıyanların sayısının tablodakine eşit olduğu.
