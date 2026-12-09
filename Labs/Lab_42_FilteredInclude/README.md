# Lab_42 — Kimlik Çözümlemesi: Filtreli Include

İlgili yazı: [#42 — Kimlik Çözümlemesi](https://blog.furkantural.com/Home/Post/42)

Bu yazının üç laboratuvarı var. Üçü de konsol uygulaması ve her biri ayrı bir birim ölçüyor:

| Laboratuvar | Ölçülen |
|---|---|
| [Lab_42_StaleReads](../Lab_42_StaleReads) | Veritabanındaki değeri taşımayan yazı |
| **Lab_42_FilteredInclude** (bu) | Filtreli `Include` sonrası koleksiyondaki yorum |
| [Lab_42_NoTrackingIdentity](../Lab_42_NoTrackingIdentity) | Açılır listedeki kategori seçeneği |

## İddia

İlk 100 yazının her birinin 2 ile 5 arasında yorumu var; toplam 365. Liste sayfası her yazının
yalnızca son yorumunu gösteriyor ve onu filtreli bir `Include` ile yüklüyor:

```csharp
db.Blogs
    .Where(b => b.PublishedAt <= sinir)
    .Include(b => b.Comments.OrderByDescending(c => c.Id).Take(1))
```

Değişen şey aynı context'te bu sorgudan önce ne okunduğu. Ölçülen şey, 100 yazının `Comments`
koleksiyonlarındaki yorumların toplamı.

## Kanıt

```text
Senaryo                                                  Yorum  Beklenen      Süre     Bellek  Sonuç
──────────────────────────────────────────────────────  ──────  ─────────  ───────  ─────────  ─────
1) Taze context                                            100  = 100       120 ms     2,2 MB  GEÇTİ
2) Aynı context, önce her yazının ilk yorumu okundu        200  = 200        23 ms     1,1 MB  GEÇTİ
3) Aynı context, önce yazıların bütün yorumları okundu     365  = 365        14 ms     1,3 MB  GEÇTİ
4) AsNoTracking, önce bütün yorumlar okundu                100  = 100        17 ms     1,4 MB  GEÇTİ
5) ChangeTracker.Clear(), önce bütün yorumlar okundu       100  = 100        11 ms     1,1 MB  GEÇTİ
```

Okuma notları:

- **1, filtre yazıldığı gibi.** Taze context'te her yazının koleksiyonunda yalnızca son yorumu var.
- **2, ilgisiz görünen bir sorgu.** Aynı context'te sayfanın başka bir bileşeni için her yazının ilk
  yorumu okundu (`Select(b => b.Comments.OrderBy(c => c.Id).First())`). Varlık döndüren projeksiyon
  izlenir. Yazılar izlenmeye başlayınca EF izlenen yorumları yabancı anahtarlarına göre koleksiyonlara
  bağladı (navigation fix-up). Her yazının en az 2 yorumu olduğu için ilk yorum son yorumdan farklı;
  her koleksiyonda 2 yorum, toplam 200.
- **3, filtrenin hiç etkisi kalmıyor.** Önce yazıların bütün yorumları okunmuşsa koleksiyonlar izlenen
  bütün yorumlarla dolar: 365. Filtre SQL'de yine çalıştı ve veritabanından yalnızca son yorumlar
  geldi; fazlası bellekte zaten izlenen kayıtlardan bağlandı.
- **4 ve 5, iki çıkış.** İzlenmeyen sorgu yeni örnekler kurar ve izlenen kayıtlara bağlanmaz.
  `ChangeTracker.Clear()` bağlanacak kaydı ortadan kaldırır. İkisinde de koleksiyonlarda 100 yorum var.

EF Core belgesi bu davranışı filtreli `Include` için açıkça yazar: izlenen sorgularda daha önce
okunmuş ve izlenen bütün ilgili varlıklar, filtreye uymasalar da sonuçta görünür.

## Çalıştır

```powershell
dotnet user-secrets set "ConnectionStrings:LabsConnection" "<baglanti-dizesi>" --project .
dotnet run
```

## Neden bu sayılar sabit

Laboratuvar veri değiştirmez. 365, tohumdan bağımsız bir `CountAsync` ile okunur ve beklentiye o
sayı konur. Tohum her yazıya 2–5 yorum verdiğinde toplam 200 ile 500 arasında kalmalı ve 2 yorumdan
azı olan yazı bulunmamalı; tutmazsa laboratuvar başlamadan fırlatır.

Beklentiler ölçümden değil şu gerekçeden gelir ve koda gömülüdür:

- filtre her yazıya 1 yorum bırakır → 100
- izlenen ilk yorumlar fix-up ile eklenir; ilk ve son yorum farklıdır → 2 × 100 = 200
- izlenen bütün yorumlar eklenir → yorumların toplamı, 365
- izlenmeyen sorgu ve boşaltılmış defter fix-up yapmaz → 100

Kurulumun gerçekten kurulduğu da denetlenir. Her senaryoda yazı sorgusu tam 100 yazı döndürmeli.
Filtreli sorgu her senaryoda veritabanından tam 100 satır okumalı: yazı başına bir satır, yanında
son yorumu. Önce okunan yorum sorgusu 100 ilk yorumu ya da 365 yorumun hepsini döndürmeli. Her yazının
koleksiyonunda, ayrı bir sorguyla bulunan son yorumu bulunmalı. Herhangi biri tutmazsa laboratuvar
fırlatır.

Süre ve bellek sütunları denetlenmez ve yazıda kullanılmaz. Laboratuvar son hâliyle üst üste beş
kez koşturuldu ve beşinde de aynı sayıları verdi.
