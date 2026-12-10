# Lab_43 — Tablo Kuyruğu: Sahiplenme

İlgili yazı: [#43 — Tablo Kuyruğu](https://blog.furkantural.com/Home/Post/43)

Bu yazının üç laboratuvarı var. Üçü de konsol uygulaması, üçü de ortak SQL Server'da kendi tablosunu
kurup sonunda kaldırıyor ve her biri ayrı bir birim ölçüyor:

| Laboratuvar | Ölçülen |
|---|---|
| **Lab_43_QueueClaim** (bu) | Bir işin birden fazla işlenme sayısı |
| [Lab_43_QueueBlocking](../Lab_43_QueueBlocking) | Kilitte bekleyip zaman aşımına düşen işçi |
| [Lab_43_QueueCrash](../Lab_43_QueueCrash) | İşçi ölünce bitmemiş kalan iş |

## İddia

Bir tabloda (`Id`, `Durum`; `(Durum, Id)` üzerinde dizin) 100 bekleyen iş var ve 4 işçi aynı anda
çalışıyor. Her işçinin kendi context'i ve bağlantısı var. Her turda işçiler sıradaki işi birbiri ardına
okuyor, dördü de okuyana kadar bekliyor, sonra okuduğu işi sahiplenip işliyor ve bitti olarak işaretliyor.
Bu sıralama, üretimde iki işçinin okuması ile güncellemesi arasına başka bir işçinin okuması girdiğinde
olanı her turda zorluyor. Değişen şey sahiplenmenin yolu. Ölçülen şey işlenme sayısının 100'ü aşan kısmı.

## Kanıt

```text
Senaryo                                         Fazla işleme  Beklenen      Süre     Bellek  Sonuç
──────────────────────────────────────────────  ────────────  ─────────  ───────  ─────────  ─────
1) Oku, sonra güncelle (LINQ + SaveChanges)              300  = 300       471 ms    20,8 MB  GEÇTİ
2) UPDLOCK + READPAST, transaction yok                   300  = 300       303 ms    16,6 MB  GEÇTİ
3) Koşullu güncelleme (WHERE Durum = Bekliyor)             0  = 0         202 ms    14,0 MB  GEÇTİ
4) UPDLOCK + READPAST, transaction içinde                  0  = 0         140 ms     4,7 MB  GEÇTİ
5) Tek cümlede sahiplenme (UPDATE ... OUTPUT)              0  = 0         359 ms     3,7 MB  GEÇTİ
```

Okuma notları:

- **1, en yaygın kalıp.** `FirstOrDefaultAsync(x => x.Durum == Bekliyor)` ile oku, `Durum = Isleniyor` yaz,
  `SaveChangesAsync`. Okuma ile yazma arasında hiçbir şey işi korumuyor: dört işçi aynı işi okudu ve
  dördü de güncelledi. Her iş 4 kez işlendi; 100 turda 300 fazla işleme.
- **2, ipucu tek başına yetmiyor.** `UPDLOCK, READPAST, ROWLOCK` yazıldı ama transaction yok. Kilit
  `SELECT` cümlesinin sonunda bırakıldı; sıradaki işçi aynı satırı kilitsiz buldu ve okudu. Sonuç 1 ile
  aynı. Okumalar sıraya konmadığı ilk denemelerde iki `SELECT` zaman zaman üst üste bindi; o anda
  birinin cümle süresince tuttuğu kilit ötekine `READPAST` ile atlatıldı ve sayı koşudan koşuya değişti.
  Yani bu yol testte çoğu zaman doğru görünür.
- **3, iyimser sahiplenme.** Okuma yine kilitsiz, ama sahiplenme koşullu: `ExecuteUpdateAsync` yalnızca
  `Id == id && Durum == Bekliyor` satırını günceller. Dört işçiden yalnızca birinin `UPDATE`'i 1 satır
  döndürdü, diğer üçünün 0. Fazla işleme yok; ama her turda 3 deneme boşa gitti ve 100 iş 100 turda bitti.
  Tamamı EF Core LINQ ile yazılır.
- **4, kötümser sahiplenme.** Transaction açılıyor, `SELECT TOP (1) … WITH (UPDLOCK, READPAST, ROWLOCK)`
  sıradaki işi kilitliyor ve kilit commit'e kadar duruyor. Sonraki işçinin okuması kilitli satırı
  `READPAST` ile atlayıp bir sonrakini alıyor: her turda 4 farklı iş, 25 tur. EF Core LINQ kilit ipucu
  üretmez; okuma `SqlQueryRaw` ile yazıldı.
- **5, okuma ve sahiplenme tek cümle.** `WITH Siradaki AS (SELECT TOP (1) … WITH (UPDLOCK, READPAST,
  ROWLOCK) … ORDER BY Id) UPDATE Siradaki SET Durum = 1 OUTPUT inserted.Id`. Satır seçildiği anda
  `Isleniyor` oluyor ve hangi satırın alındığı `OUTPUT` ile dönüyor; ayrı bir transaction gerekmiyor.
  25 tur, fazla işleme yok.

## Çalıştır

```powershell
dotnet user-secrets set "ConnectionStrings:LabsConnection" "<baglanti-dizesi>" --project .
dotnet run
```

Laboratuvar `Lab43_Sahiplenme` tablosunu her senaryodan önce yeniden kurar ve sonunda kaldırır; ortak
tohum verisine dokunmaz.

## Neden bu sayılar sabit

Turlar iki engelle hizalanır: okumalardan sonra ve işin bitirilmesinden sonra. Bir turdaki okumalar bir
semafor ile birbiri ardına yapılır. Böylece bir işçinin okuması, öteki işçinin aynı turdaki güncellemesini
asla görmez; her senaryo her koşuda aynı sıralamayla çalışır.

Beklentiler ölçümden değil şu gerekçeden gelir ve koda gömülüdür:

- 1 ve 2'de okuma anında hiçbir iş kilitli değildir → dört işçi aynı işi okur ve işler → 100 × 3 = 300
- 3'te dördü aynı işi okur, koşullu `UPDATE`'i yalnızca biri geçer → 0; boşa giden deneme 100 × 3 = 300
- 4 ve 5'te ilk okuma işi turun sonuna kadar kilitler, sonrakiler onu atlar → 0; 100 / 4 = 25 tur

Kurulumun gerçekten kurulduğu da denetlenir. Tur sayısı 1, 2 ve 3'te 100, 4 ve 5'te 25 olmalı. Boşa giden
sahiplenme 3'te 300, diğerlerinde 0 olmalı. Her senaryoda 100 işin 100'ü de en az bir kez işlenmiş ve sonunda
bitti olarak işaretlenmiş olmalı. Herhangi biri tutmazsa laboratuvar fırlatır.

Süre ve bellek sütunları denetlenmez ve yazıda kullanılmaz. Laboratuvar son hâliyle üst üste beş kez
koşturuldu ve beşinde de aynı sayıları verdi.
