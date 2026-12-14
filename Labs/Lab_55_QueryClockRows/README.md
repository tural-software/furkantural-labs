# Lab_55 — Sorgudaki Saat: Uygulama Saati 1 Saat İleri Alınınca Süresi Dolan 10 Kaydın Kaçı Bulundu

İlgili yazı: [#55 — Sorgudaki Saat](https://blog.furkantural.com/Home/Post/55)

Bu yazının iki laboratuvarı var. İkisi de şimdiki zamanın sorguya hangi yoldan girdiğine bakıyor ama farklı şeyi sayıyor:

| Laboratuvar | Soru |
|---|---|
| **Lab_55_QueryClockRows** (bu) | Uygulamanın saati 1 saat ileri alınınca sorgu süresi dolan 10 kaydın kaçını buluyor |
| [Lab_55_QueryClockSql](../Lab_55_QueryClockSql) | EF Core SQL'e kaç sunucu saati çağrısı yazıyor |

## İddia

Laboratuvar SQL Server'da kendi üç tablosunu (`Lab55_SureliKayitlar`, `Lab55_SistemSuzgecliKayitlar`,
`Lab55_SaatSuzgecliKayitlar`) kuruyor ve bitince kaldırıyor. Her tabloda aynı 20 kayıt var: 10'unun bitişi kuruluştan
30 dakika, 10'unun 2 saat sonra. Uygulamanın saati, yani bir `IUygulamaSaati` (sahte saat) ve bir `TimeProvider`,
kuruluştan 1 saat ileride. Uygulamanın saatine göre süresi dolan kayıt 10.

Her senaryo şimdiki zamanı sorguya farklı bir yoldan veriyor. Ölçülen birim "Süresi dolmuş": sorgunun süresi dolmuş
saydığı kayıt. Küresel süzgeç senaryolarında süzgeç süresi dolanları gizliyor; sayı 20 eksi görünen kayıt.

## Kanıt

```text
Senaryo                                                 Süresi dolmuş  Beklenen      Süre     Bellek  Sonuç
──────────────────────────────────────────────────────  ─────────────  ─────────  ───────  ─────────  ─────
1) Uygulama saati değişkene alındı                                 10  = 10         26 ms     166 KB  GEÇTİ
2) DateTime.UtcNow değişkene alındı                                 0  = 0           3 ms      78 KB  GEÇTİ
3) Sorgunun içinde saat.UtcNow                                     10  = 10          3 ms     141 KB  GEÇTİ
4) Sorgunun içinde TimeProvider.GetUtcNow()                        10  = 10          9 ms     166 KB  GEÇTİ
5) Sorgunun içinde DateTime.UtcNow                                  0  = 0           9 ms     136 KB  GEÇTİ
6) ExecuteDeleteAsync, uygulama saati değişkende                   10  = 10         42 ms     626 KB  GEÇTİ
7) ExecuteDeleteAsync, sorgunun içinde DateTime.UtcNow              0  = 0           5 ms     198 KB  GEÇTİ
8) Küresel sorgu süzgecinde DateTime.UtcNow                         0  = 0           9 ms     141 KB  GEÇTİ
9) Küresel sorgu süzgecinde context'in uygulama saati              10  = 10          9 ms     150 KB  GEÇTİ
```

Sayının yanında laboratuvar şunları da denetliyor; tutmazsa süreç istisnayla düşüyor:

- Sorgunun döndürdüğü her kayıt, süresi gerçekten dolan 10 kayıttan biri.
- `ExecuteDeleteAsync` senaryoları transaction içinde çalışıyor ve geri alınıyor; sonrasında tabloda 20 kayıt var.
- Başlamadan önce veritabanı sunucusunun saati uygulamanınkinden en fazla 10 dakika farklı.

## Okuma notları

- **Sorgunun içindeki `DateTime.UtcNow` uygulamadan değil veritabanından okunuyor.** EF Core bu üyeyi istemcide
  hesaplamıyor (`EvaluatableExpressionFilter`); SQL Server'da `GETUTCDATE()` olarak çeviriyor. Sorgu sunucunun gerçek
  saatini kullandı ve uygulamanın 1 saat ilerideki saatine göre dolan 10 kaydın hiçbirini bulmadı (5). Aynı çeviri
  `ExecuteDeleteAsync`'te hiçbir kaydı silmedi (7), küresel süzgeçte 20 kaydın 20'sini gösterdi (8).
- **Uygulamanın saatinden okunan değer parametre oluyor.** Değişkene alınan (1) ya da sorgunun içinde doğrudan yazılan
  `saat.UtcNow` (3) ve `TimeProvider.GetUtcNow()` (4) sorgu çalışırken istemcide hesaplandı; 10 kaydın 10'u bulundu.
  Süzgeç context'in saatine bağlanınca da her sorgu onu parametre olarak okudu (9).
- **Değişkene almak tek başına yetmiyor.** `var simdi = DateTime.UtcNow` parametre olarak gitti ama değer
  uygulamanın gerçek saatinden okundu: 0 (2). Sonucu belirleyen, değerin hangi saatten okunduğu.

## Çalıştır

```powershell
dotnet run --project Labs/Lab_55_QueryClockRows
```

SQL Server gerekir; bağlantı dizesi `ConnectionStrings:LabsConnection` (user-secrets ya da
`FTLABS_ConnectionStrings__LabsConnection`). Laboratuvar kendi tablolarını kurar ve bitince kaldırır.

## Neden bu sayılar sabit

Kayıtların bitişi uygulamanın saatine 30 dakika ve 2 saat uzaklıkta; sahte saat 1 saat ileride. Sunucunun saati
uygulamanınkinden 10 dakikadan az saptığı sürece hangi kaydın dolmuş sayılacağı yalnızca sorgunun hangi saati okuduğuna
bağlı; laboratuvar bu varsayımı başta denetliyor. Saat dilimine bağlı bir senaryo yok: `DateTime.Now` ve
`DateTime.Today` yalnızca ikinci laboratuvarda, SQL metni olarak sayılıyor. EF Core 10.0.16 ve SQL Server üzerinde
laboratuvar 20 kez çalıştırıldı ve 20'sinde de aynı dokuz sayıyı verdi.
