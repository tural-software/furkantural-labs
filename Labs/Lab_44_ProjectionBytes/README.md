# Lab_44 — Projeksiyon: Liste Sayfasının Baytı

İlgili yazı: [#44 — Projeksiyon](https://blog.furkantural.com/Home/Post/44)

Bu yazının iki laboratuvarı var ve her biri ayrı bir birim ölçüyor:

| Laboratuvar | Ölçülen |
|---|---|
| **Lab_44_ProjectionBytes** (bu) | SQL Server'dan bağlantıya gelen bayt |
| [Lab_44_ListPayload](../Lab_44_ListPayload) | API'nin yazdığı JSON yanıtının baytı |

## İddia

Tabloda 100 yazı var. Her yazının içeriği 16.000 karakter ve `nvarchar(max)` sütununda duruyor. Liste
sayfası en yeni 12 yazıyı kart olarak gösteriyor: başlık, slug, tarih, en fazla 160 karakterlik düz metin
özet ve okuma süresi (dakikada 200 kelime, yukarı yuvarlanır). Bu kartların hiçbiri içeriğin kendisini
göstermiyor. Senaryolar aynı 12 kartı farklı sorgularla kuruyor. Ölçülen şey sorgunun SQL Server'dan
bağlantıya getirdiği bayt (`SqlConnection.RetrieveStatistics()["BytesReceived"]`).

## Kanıt

```text
Senaryo                                                         Alınan bayt  Beklenen          Süre     Bellek  Sonuç
──────────────────────────────────────────────────────────────  ───────────  ─────────────  ───────  ─────────  ─────
1) Varlık olarak oku, kartı bellekte kur                            390.988  384000–396000    21 ms     4,9 MB  GEÇTİ
2) Aynısı, AsNoTracking                                             390.988  384000–396000    59 ms     3,9 MB  GEÇTİ
3) Select(y => y.ToListeKarti())                                    390.988  384000–396000    19 ms     3,9 MB  GEÇTİ
4) Select(new ListeKarti { Ozet = Ozetle(y.Icerik) })               386.985  384000–396000    29 ms     4,0 MB  GEÇTİ
5) Select(... Ozet = y.Icerik.Substring(0, 160))                      6.293  ≤ 12000          14 ms     194 KB  GEÇTİ
6) Select(... Ozet = y.Ozet, KelimeSayisi) — yazarken saklandı        6.101  ≤ 12000           3 ms     197 KB  GEÇTİ
7) Dapper SELECT *, içeriksiz sınıfa                                390.988  384000–396000    94 ms     174 KB  GEÇTİ
8) Dapper, sütun listesiyle                                           6.101  ≤ 12000           3 ms      96 KB  GEÇTİ
```

Okuma notları:

- **1 ve 2, izleme bayt değiştirmez.** Varlık okunup kart bellekte kurulduğunda sekiz sütunun hepsi geldi.
  `AsNoTracking` değişiklik izleyicisini kapattı ama SQL'e dokunmadı; aynı sütunlar, aynı 390.988 bayt.
- **3, projeksiyon yazıldı ama sütun listesi daralmadı.** `Select(y => y.ToListeKarti())` derlendi, doğru
  kartları üretti ve hiçbir uyarı vermedi. EF Core metodun içini göremez; metot varlığın tamamını aldığı için
  sorgu bütün sütunları istedi:

  ```sql
  SELECT TOP(@p) [l].[Id], [l].[Baslik], [l].[GoruntulenmeSayisi], [l].[Icerik], [l].[KelimeSayisi],
         [l].[OlusturmaTarihi], [l].[Ozet], [l].[Slug]
  FROM [Lab44_Yazilar] AS [l]
  ORDER BY [l].[Id] DESC
  ```

- **4, sütunlar seçildi ama ağır olan yine geldi.** Kart alan alan kuruldu; özet ve okuma süresi ise
  `Metin.Ozetle(y.Icerik)` ve `Metin.KelimeSay(y.Icerik)` ile C#'ta hesaplandı. EF Core bu iki çağrıyı SQL'e
  çeviremediği için içeriği olduğu gibi getirdi: `SELECT [l].[Id], [l].[Baslik], [l].[Slug], [l].[Icerik],
  [l].[OlusturmaTarihi]`. Kazanç yalnızca seçilmeyen küçük sütunlar kadar: 4.003 bayt.
- **5, bayt düştü ama kart bozuldu.** `y.Icerik.Substring(0, 160)` SQL'e çevrildi
  (`SUBSTRING([l].[Icerik], 0 + 1, 160)`) ve içerik ağa çıkmadı. Ama kesilen şey Markdown'ın kendisi:
  12 özetin 12'sinde ham Markdown işareti (`` ` ``, `#`, `*`) var. Okuma süresi için de kelime sayısı gerekiyor
  ve ilk 160 karakter bunu veremiyor; kartta okuma süresi 0 kaldı. Laboratuvar bu iki durumu ayrıca denetliyor.
- **6, özet yazarken hesaplandı.** Yazı kaydedilirken özet ve kelime sayısı hesaplanıp `Ozet` ve
  `KelimeSayisi` sütunlarına yazıldı. Liste sorgusu yalnızca bu sütunları istedi; kart doğru, içerik hiç
  gelmedi. 390.988 yerine 6.101 bayt.
- **7, Dapper `SELECT *` yazınca sınıfın ne olduğu önemli değil.** Eşlenen `KartSatiri` sınıfında `Icerik`
  özelliği yok. Dapper sütunu okudu ve attı; sunucu yine sekiz sütunu gönderdi. Bayt 1 ile aynı.
- **8, Dapper'da çözüm sütun listesi.** `SELECT TOP (@Boyut) Id, Baslik, Slug, Ozet, KelimeSayisi,
  OlusturmaTarihi`: 6 ile aynı sütunlar, aynı bayt.

## Çalıştır

```powershell
dotnet user-secrets set "ConnectionStrings:LabsConnection" "<baglanti-dizesi>" --project .
dotnet run
```

Laboratuvar `Lab44_Yazilar` tablosunu başta kurar, 100 yazıyı ekler ve sonunda tabloyu kaldırır; ortak tohum
verisine dokunmaz.

## Neden bu sayılar sabit

Yazıların içeriği, başlığı ve kimliği koddan üretilir: her içerik aynı altı paragrafın farklı bir yerinden
başlayıp tam 16.000 karakterde kesilir ve kimlikler elle verilir. Her senaryo kendi context'ini açar,
bağlantıyı açık tutar ve önce bir `SELECT 1` gönderir; bağlantı havuzunun sıfırlama yanıtı bu komuta düşer.
Sayaç ondan sonra sıfırlanır ve yalnızca kartları getiren sorgu ölçülür.

Beklentiler ölçümden değil şu gerekçeden gelir ve koda gömülüdür:

- İçeriği getiren senaryolarda yalnızca içerik 12 × 16.000 karakter × 2 bayt = 384.000 bayttır
  (`nvarchar` UTF-16 taşır). Geri kalan sütunlar ve protokol yükü kart başına 1 KB'ı geçmez → 384.000–396.000.
- İçeriği getirmeyen senaryolarda kart başına 1 KB'tan az veri vardır → en fazla 12.000.

Kurulumun gerçekten kurulduğu da denetlenir: 5 dışındaki her senaryo, içerikten C#'ta hesaplanan 12 kartın
birebir aynısını üretmek zorundadır. 5'te 12 özetin 12'sinde Markdown işareti bulunmalı ve okuma süresi 0
olmalıdır. Biri tutmazsa laboratuvar fırlatır.

Süre ve bellek sütunları denetlenmez ve yazıda kullanılmaz. Laboratuvar son hâliyle üst üste beş kez
koşturuldu ve beşinde de aynı sayıları verdi.
