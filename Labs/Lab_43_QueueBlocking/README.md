# Lab_43 — Tablo Kuyruğu: Kilitte Bekleme

İlgili yazı: [#43 — Tablo Kuyruğu](https://blog.furkantural.com/Home/Post/43)

Bu yazının üç laboratuvarı var. Üçü de konsol uygulaması, üçü de ortak SQL Server'da kendi tablosunu
kurup sonunda kaldırıyor ve her biri ayrı bir birim ölçüyor:

| Laboratuvar | Ölçülen |
|---|---|
| [Lab_43_QueueClaim](../Lab_43_QueueClaim) | Bir işin birden fazla işlenme sayısı |
| **Lab_43_QueueBlocking** (bu) | Kilitte bekleyip zaman aşımına düşen işçi |
| [Lab_43_QueueCrash](../Lab_43_QueueCrash) | İşçi ölünce bitmemiş kalan iş |

## İddia

Bir tabloda 10 bekleyen iş var. Bir işçi sıradaki işi (1 numara) sahipleniyor ve işini bitirmeden duruyor.
Ardından 3 işçi aynı anda sıradaki işi istiyor. Her bağlantıda `SET LOCK_TIMEOUT 2000` var; 2 saniye
içinde alınamayan kilit 1222 numaralı hatayla biter. Değişen şey sahiplenmenin yolu ve işi tutan
işçinin transaction'ı açık tutup tutmadığı. Ölçülen şey zaman aşımına düşen işçi sayısı.

## Kanıt

```text
Senaryo                                              Bekleyen işçi  Beklenen      Süre     Bellek  Sonuç
───────────────────────────────────────────────────  ─────────────  ─────────  ───────  ─────────  ─────
1) UPDLOCK, transaction içinde                                   3  = 3        2222 ms     3,0 MB  GEÇTİ
2) UPDLOCK + READPAST, transaction içinde                        0  = 0          35 ms     830 KB  GEÇTİ
3) UPDATE ... OUTPUT + READPAST, transaction içinde              0  = 0          24 ms     786 KB  GEÇTİ
4) Koşullu güncelleme, transaction açık tutuldu                  3  = 3        2060 ms     993 KB  GEÇTİ
5) Koşullu güncelleme, sahiplenme hemen kaydedildi               0  = 0          25 ms     792 KB  GEÇTİ
```

Okuma notları:

- **1, `READPAST` olmadan.** Rakiplerin `UPDLOCK`'lı okuması tutulan işin kilidine çarptı ve orada bekledi.
  Arkasında bekleyen 9 iş olmasına rağmen hiçbiri onlara geçemedi; üçü de 2 saniye sonra zaman aşımına
  düştü. Kilit çifte işlemeyi önler ama kuyruğu tek şeride indirir.
- **2 ve 3, `READPAST` ile.** Kilitli satır atlandı: rakipler 2, 3 ve 4 numaralı işleri aldı, kimse
  beklemedi. Tek cümlelik `UPDATE … OUTPUT` da aynı atlamayı yapar.
- **4, iyimser yol da bekler.** Rakipler 1 numaralı işi hâlâ bekliyor olarak okudu (bu veritabanında
  `READ_COMMITTED_SNAPSHOT` açık; okuma kaydedilmiş sürümü görür) ve koşullu `UPDATE` ile almaya çalıştı.
  `UPDATE` işi tutan transaction'ın kilidine çarptı: üçü de zaman aşımına düştü. `READ_COMMITTED_SNAPSHOT`
  kapalı bir veritabanında okumanın kendisi kilide çarpardı; bunu ölçmedim. Laboratuvar ayarın o anki
  değerini iddia satırına yazar.
- **5, sahiplenme hemen kaydedilince.** İşi tutan işçi sahiplenmeyi kaydedip işini transaction dışında
  yapıyor; tutulan bir kilit yok. Rakipler sıradaki işi gördü ve aralarında yarıştı: kazanan aldı, aynı işi
  okuyup geç kalanın `UPDATE`'i 0 satır döndürdü. Kilitler yalnızca `UPDATE` cümlesi süresince tutuldu;
  kimse beklemedi.

## Çalıştır

```powershell
dotnet user-secrets set "ConnectionStrings:LabsConnection" "<baglanti-dizesi>" --project .
dotnet run
```

Laboratuvar `Lab43_Bekleme` tablosunu her senaryodan önce yeniden kurar ve sonunda kaldırır; ortak tohum
verisine dokunmaz. `LOCK_TIMEOUT` başka laboratuvarlara sızmasın diye bağlantı havuzu kapalıdır.

## Neden bu sayılar sabit

Rakipler, işi tutan işçi işi aldıktan sonra başlar; tutulan kilit o anda yerindedir. Sayılan şey zaman
aşımı hatasıdır, süre değil; 2 saniyelik bekleme süresi yalnızca bekleyenin bir sonuca ulaşmasını sağlar.

Beklentiler ölçümden değil şu gerekçeden gelir ve koda gömülüdür:

- kilitli okuma, kilitli satırı atlamıyorsa (`READPAST` yoksa) onu bekler → 3
- `READPAST` kilitli satırı atlar → 0
- koşullu `UPDATE`, açık transaction'ın tuttuğu satıra çarpar → 3
- açık transaction yoksa tutulan kilit de yoktur → 0

Kurulumun gerçekten kurulduğu da denetlenir. İşi tutan işçi bir iş almış olmalı ve hiçbir rakip o işi
almamalı. 2 ve 3'te rakipler tam olarak tutulan işten sonraki 3 işi almalı; 5'te en az biri iş almalı ve iki
rakip aynı işi almamalı. Herhangi biri tutmazsa laboratuvar fırlatır.

Süre ve bellek sütunları denetlenmez ve yazıda kullanılmaz. Laboratuvar son hâliyle üst üste beş kez
koşturuldu ve beşinde de aynı sayıları verdi.
