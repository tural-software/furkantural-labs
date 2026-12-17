# Lab_62 — Over-Posting: Düzenleme Formunda Olmayan Alan İstek Gövdesiyle Gelince 10 İsteğin Kaçında Tabloya Yazılıyor

İlgili yazı: [#62 — Over-Posting](https://blog.furkantural.com/Home/Post/62)

## İddia

Düzenleme formunda yalnızca başlık ve içerik var. Formun göndermediği bir alanı istemci gövdeye kendisi
ekleyebilir; sunucunun formu nereye bağladığı ve değerleri varlığa nasıl kopyaladığı, o alanın tabloya ulaşıp
ulaşmayacağını belirliyor.

Laboratuvar, gerçek bir Kestrel üzerinde minimal API ve MVC düzenleme uçları açıyor. Her senaryo yorumu
olmayan 10 yazıya (5001–5010) birer düzenleme isteği gönderiyor. Gövde başlık ve içeriğin yanında iki fazla
içerikten birini taşıyor:

| Fazla içerik | Gövdede |
|---|---|
| Görüntülenme | `"viewCount": 1000000` (formda `ViewCount=1000000`) |
| Yorum listesi | `"comments": [{ "author": "Ziyaretçi", "body": "..." }]` |

Ölçülen birim "Geçen": 10 isteğin kaçında gövdedeki fazla içeriğin tabloya yazıldığı. Satırın görüntülenmesi
1.000.000 olduysa ya da yazıya yeni bir yorum eklendiyse istek geçmiş sayılıyor. Tohumda görüntülenmeler
0–5.000 aralığında, seçilen yazıların hiç yorumu yok.

Beklentiler ilk çalıştırmadan önce yazıldı:

- **Varlık gövdeye bağlanırsa** formun göremediği her özellik bağlanabilir. `Update` her sütunu değişmiş
  sayar ve görüntülenmeyi de yazar (1). `Attach` ile yalnızca başlık ve içerik işaretlenirse UPDATE o iki
  sütunu yazar (2). Ama `Attach` grafiğin tamamını izler; anahtarı olmayan yorum eklenecek kayıt olarak
  izlenir ve `SaveChanges` onu ekler (3).
- **Dar DTO'da** fazla alanların karşılığı yoktur. System.Text.Json bilinmeyen alanı varsayılan olarak atlar;
  değerler elle de, `SetValues` ile de kopyalansa tabloya bir şey geçmez (4, 5).
- **Okuma DTO'sunda** görüntülenme bir özellik olarak durur ve bağlanır. Kod yalnızca başlık ve içeriği elle
  kopyalarsa değer varlığa geçmez (6). `SetValues` ise adı eşleşen her özelliği kopyalar (7). Konumsal
  record'un özellikleri kurulduktan sonra değiştirilemez, ama serileştirici değeri zaten kurucuya verir (8).
- **`JsonUnmappedMemberHandling.Disallow`** fazla alanı istisnaya çevirir. İstek 400 alır ve başlık da
  yazılmaz (9).
- **MVC form bağlayıcısı** formdaki her anahtarı aynı adlı özelliğe bağlar (10). `[Bind("Id,Title,Content")]`
  listede olmayan anahtarı bağlamaz (11). `[Bind]` değer sağlayıcılarından gelen bağlamayı süzer. Gövde JSON
  olduğunda değeri girdi biçimlendiricisi okur ve `[Bind]` ona uygulanmaz (12).

Laboratuvarın ilk sürümü 11 senaryoyla yazıldı ve ilk çalıştırmada 11'i de beklentiyi tuttu. Ardından 5.
senaryo eklendi: 54. yazı izlemesiz okumada `SetValues(form)`'u değişeni yazan bir yol olarak gösteriyordu.
Sorunun `SetValues`'ta mı yoksa formun biçiminde mi olduğunu ayırmak için dar DTO ile `SetValues` da ölçüldü.
Beklentisi (0) çalıştırmadan önce yazıldı.

## Kanıt

```text
Senaryo                                                                          Geçen  Beklenen      Süre     Bellek  Sonuç
──────────────────────────────────────────────────────────────────────────────  ──────  ─────────  ───────  ─────────  ─────
1) Minimal API, Blog gövdeden + Update — viewCount                                  10  = 10        281 ms     4,6 MB  GEÇTİ
2) Minimal API, Blog gövdeden + Attach, iki alan işaretli — viewCount                0  = 0          20 ms     1,7 MB  GEÇTİ
3) Minimal API, Blog gövdeden + Attach, iki alan işaretli — comments                10  = 10         70 ms     2,6 MB  GEÇTİ
4) Minimal API, dar DTO, elle kopya — viewCount + comments                           0  = 0          24 ms     2,0 MB  GEÇTİ
5) Minimal API, dar DTO + SetValues — viewCount + comments                           0  = 0          21 ms     1,9 MB  GEÇTİ
6) Minimal API, okuma DTO'su, elle kopya — viewCount                                 0  = 0          20 ms     1,8 MB  GEÇTİ
7) Minimal API, okuma DTO'su + SetValues — viewCount                                10  = 10         19 ms     1,9 MB  GEÇTİ
8) Minimal API, konumsal record + SetValues — viewCount                             10  = 10         19 ms     1,9 MB  GEÇTİ
9) Minimal API, dar DTO + Disallow — viewCount                                       0  = 0          14 ms     1,5 MB  GEÇTİ
10) MVC form, Blog + Update — ViewCount                                             10  = 10         44 ms     2,3 MB  GEÇTİ
11) MVC form, [Bind("Id,Title,Content")] Blog + Update — ViewCount                   0  = 0          26 ms     1,9 MB  GEÇTİ
12) [ApiController] JSON, [Bind("Id,Title,Content")] Blog + Update — viewCount      10  = 10         23 ms     2,1 MB  GEÇTİ
```

Senaryolarda kullanılan tipler ve uçlar:

| Tip | Özellikler | Dosya |
|---|---|---|
| `Blog` | Laboratuvarın varlığı; `ViewCount` ve `Comments` dahil | `Core/FurkanTural_Labs_Domain/Entities/Blog.cs` |
| `YaziDuzenleme` | `Title`, `Content` | `Modeller.cs` |
| `YaziDto` | `Title`, `Content`, `ViewCount` | `Modeller.cs` |
| `YaziKaydi` | `record YaziKaydi(string Title, string Content, int ViewCount)` | `Modeller.cs` |
| `KatiYaziDuzenleme` | `Title`, `Content`; `[JsonUnmappedMemberHandling(Disallow)]` | `Modeller.cs` |

Minimal API uçları `Uclar.cs`'te, MVC uçları `YaziControllers.cs`'te. MVC uçları iskele (scaffold) şablonunun
düzenleme eylemini izliyor: `if (id != yazi.Id) return NotFound(); db.Update(yazi);`.

Bir sıfır, isteğin başarısız olmasından da çıkabilirdi. Bu yüzden her istek için iki şey ayrıca denetleniyor:
yanıt kodu ve başlığın gerçekten yazılıp yazılmadığı. 9 dışındaki her senaryoda 10 isteğin 10'u 204 aldı ve
başlık yazıldı. 9'da 10'unun 10'u 400 aldı ve başlık yazılmadı. Biri bile farklı olursa laboratuvar
istisnayla düşüyor.

## Okuma notları

- **Varlığı bağlamak formu genişletir.** Gövdeye eklenen görüntülenme, `Update` ile 10 isteğin 10'unda
  tabloya yazıldı (1). Form değil varlık bağlandığı için formda olmayan her özellik isteğe açık.
- **`Attach` sütunu korur, grafiği korumaz.** Yalnızca başlık ve içerik işaretlenince görüntülenme geçmedi
  (2). Aynı uca gövdeyle gelen yorum listesi 10 isteğin 10'unda tabloya eklendi (3).
- **Sorun `SetValues`'ta değil, kaynağın biçiminde.** Dar DTO'yla `SetValues` hiçbir şey geçirmedi (5).
  Görüntülenmeyi de taşıyan okuma DTO'suyla 10'unu geçirdi (7). Aynı okuma DTO'su elle kopyalanınca 0 (6).
- **Değişmezlik bağlamayı durdurmaz.** Konumsal record'la sonuç 7 ile aynı: 10 (8).
- **`[Bind]` içerik türüne bağlı.** Aynı öznitelik formda görüntülenmeyi durdurdu (11), JSON gövdede durdurmadı
  (12). `[ApiController]` karmaşık tipli parametreyi gövdeden bağlar; iskeleden kopyalanan `[Bind]` orada
  etkisiz kalır.
- **Disallow sessizliği bozar.** Fazla alan dar DTO'da da tabloya geçmiyor (4). Disallow ayrıca isteği 400
  ile reddediyor (9); istemci yanlış bir alan gönderdiğini öğreniyor.

## Çalıştır

```powershell
dotnet run --project Labs/Lab_62_OverPosting
```

Veritabanı gerekir. Bağlantı dizesi depo kökündeki `Directory.Build.props`'ta anlatılan ortak secret deposundan ya
da `FTLABS_ConnectionStrings__LabsConnection` ortam değişkeninden okunur. İlk çalıştırma tohum verisini kurar.
Kestrel `127.0.0.1` üzerinde boş bir port alır.

## Neden bu sayılar sabit

Her istek kendi kapsamındaki `LabsDbContext` ile `DataSandbox.RollbackAsync` içinde çalışıyor. İşlemi açan
bir ara katman var. Bu katman uca girmeden önce yazının yorum sayısını okuyor. Uç döndükten sonra, işlem
kapanmadan, satırı izlemesiz bir sorguyla yeniden okuyor. Sonra işlemi geri alıyor. Başlık, görüntülenme ve
eklenen yorumlar tohuma hiç ulaşmıyor. İstekler sırayla gidiyor; girdiler sabit, saat ya da zamanlama sonuca
girmiyor. Ölçülen şey 0 ya da 10: bağlama ve kopyalama yolu ya her istekte aynı alanı geçiriyor ya da hiçbirinde
geçirmiyor.

Laboratuvar .NET 10.0.16 (ASP.NET Core 10.0.16), EF Core 10.0.16, Microsoft.Data.SqlClient 6.1.8 ve SQL Server
2022 (16.0) üzerinde on iki senaryoyla 11 kez çalıştırıldı ve 11'inde de aynı on iki sayıyı verdi.
