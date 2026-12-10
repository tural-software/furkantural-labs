# Lab_43 — Tablo Kuyruğu: Ölen İşçi

İlgili yazı: [#43 — Tablo Kuyruğu](https://blog.furkantural.com/Home/Post/43)

Bu yazının üç laboratuvarı var. Üçü de konsol uygulaması, üçü de ortak SQL Server'da kendi tablosunu
kurup sonunda kaldırıyor ve her biri ayrı bir birim ölçüyor:

| Laboratuvar | Ölçülen |
|---|---|
| [Lab_43_QueueClaim](../Lab_43_QueueClaim) | Bir işin birden fazla işlenme sayısı |
| [Lab_43_QueueBlocking](../Lab_43_QueueBlocking) | Kilitte bekleyip zaman aşımına düşen işçi |
| **Lab_43_QueueCrash** (bu) | İşçi ölünce bitmemiş kalan iş |

## İddia

Bir tabloda 10 bekleyen iş var. İlk işçi 1 numaralı işi sahipleniyor ve bitirmeden ölüyor. Ardından ikinci
işçi kuyrukta alabildiği her işi alıp bitiriyor. Değişen şey sahiplenmenin yolu: kaydedilen bir durum
sütunu, transaction içinde tutulan kilit ya da süresi dolan bir kira (`KiraBitis`). Ölçülen şey sonunda
bitmemiş kalan iş sayısı.

## Kanıt

```text
Senaryo                                                      Takılı iş  Beklenen      Süre     Bellek  Sonuç
───────────────────────────────────────────────────────────  ─────────  ─────────  ───────  ─────────  ─────
1) Durum sütunu (Isleniyor kaydedildi), işçi öldü                    1  = 1         228 ms     3,1 MB  GEÇTİ
2) Kilit transaction içinde (UPDLOCK + READPAST), işçi öldü          0  = 0          61 ms     1,1 MB  GEÇTİ
3) Kira süresi (30 sn), işçi öldü                                    0  = 0          25 ms     911 KB  GEÇTİ
4) Kira süresi (30 sn), işçi ölmedi, yavaşladı                       0  = 0          20 ms     716 KB  GEÇTİ
```

Okuma notları:

- **1, sahibi ölen iş.** Koşullu güncelleme sahiplenmeyi kaydetti (`Durum = Isleniyor`) ve işçi öldü.
  İkinci işçi yalnızca `Durum = Bekliyor` satırlara baktığı için 1 numaralı işi hiç almadı; kalan 9 işi
  bitirdi. İş, biri elle düzeltene kadar `Isleniyor` kalır.
- **2, kilidi transaction tutuyorsa.** İşçi transaction'ı kaydetmeden öldü; context kapanırken transaction
  geri alındı ve 1 numaralı iş yeniden `Bekliyor` oldu. İkinci işçi on işin onunu da bitirdi. Bedeli şu:
  iş süresince transaction açık kalır. Lab_43_QueueBlocking'in 2. senaryosu, `READPAST` ile bunun diğer
  işçileri bekletmediğini gösteriyor.
- **3, kira.** Sahiplenme `KiraBitis = şimdi + 30 sn` yazıyor; sorgu `Durum = 0 OR (Durum = 1 AND
  KiraBitis < @simdi)` satırlarını alabiliyor. Kira dolmadan ikinci işçi 1 numaralı işe dokunmadı; iş 30
  saniye bekledi. Kira dolunca iş yeniden alınabilir oldu ve bitirildi.
- **4, kiranın bedeli.** İlk işçi ölmedi, yalnızca kirası dolana kadar bitiremedi. İkinci işçi işi yeniden
  aldı ve bitirdi; ilk işçi de sonra bitirdi. Takılı iş yok, ama 1 numaralı iş 2 kez işlendi. Kira, işi
  "en az bir kez" işlemeyi garanti eder; "tam bir kez" için işin kendisinin tekrar edilebilir olması gerekir.

## Çalıştır

```powershell
dotnet user-secrets set "ConnectionStrings:LabsConnection" "<baglanti-dizesi>" --project .
dotnet run
```

Laboratuvar `Lab43_Cokme` tablosunu her senaryodan önce yeniden kurar ve sonunda kaldırır; ortak tohum
verisine dokunmaz.

## Neden bu sayılar sabit

İşçiler sırayla çalışır: ilk işçi işi alır ve ölür ya da durur, sonra ikinci işçi kuyruğu boşaltır. "Şimdi"
veritabanının saatinden değil laboratuvarın verdiği parametreden gelir (`@simdi`): kira 12:00:00'da 30
saniyeliğine verilir ve ikinci geçiş 12:00:31'de yapılır. Gerçek bekleme yoktur; sayılar saate bağlı değildir.

Beklentiler ölçümden değil şu gerekçeden gelir ve koda gömülüdür:

- kaydedilmiş `Isleniyor` durumunu kimse geri almaz ve ikinci işçi onu aramaz → 1
- kaydedilmemiş transaction geri alınır, iş yeniden bekler → 0
- süresi dolan kira işi yeniden alınabilir yapar → 0
- kira, işçinin öldüğünü değil yalnızca geciktiğini bilir → 0 takılı, ama iş 2 kez işlenir

Kurulumun gerçekten kurulduğu da denetlenir. İlk işçi her senaryoda 1 numaralı işi almalı. İkinci işçinin
işlediği işler sırasıyla beklenen işler olmalı: 1'de 2–10, 2'de 1–10, 3'ün ilk geçişinde 2–10 ve ikinci
geçişinde yalnızca 1, 4'te 1–10. 2'de ölen işçinin işi yeniden `Bekliyor` olmalı. 3'te kira dolmadan önce
tam 1 iş bitmemiş olmalı. 4'te 1 numaralı iş tam 2 kez işlenmiş olmalı. Herhangi biri tutmazsa laboratuvar
fırlatır.

Süre ve bellek sütunları denetlenmez ve yazıda kullanılmaz. Laboratuvar son hâliyle üst üste beş kez
koşturuldu ve beşinde de aynı sayıları verdi.
