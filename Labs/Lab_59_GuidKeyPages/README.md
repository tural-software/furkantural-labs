# Lab_59 — Guid Anahtar: 10.000 Eklemeden Sonra Kümelenmiş İndeks Kaç Yaprak Sayfa Tutuyor

İlgili yazı: [#59 — Guid Anahtar](https://blog.furkantural.com/Home/Post/59)

## İddia

Tablonun birincil anahtarı kümelenmiş bir `uniqueidentifier`. Satırlar diskte bu anahtarın sırasıyla duruyor; yeni
anahtar mevcut anahtarların hepsinden büyükse satır son sayfaya ekleniyor, değilse araya giriyor ve dolu bir sayfaya
düşerse o sayfa ortadan bölünüyor.

Burada iki karşılaştırma birbirinden ayrılıyor:

- **.NET'in `Guid.CompareTo`'su** baştaki baytlara öncelik veriyor. `Guid.CreateVersion7()` milisaniye cinsinden Unix
  zamanını tam oraya, metindeki ilk 12 hex haneye yazıyor; v7 anahtarlar .NET'te zaman sırasıyla diziliyor.
- **SQL Server'ın `uniqueidentifier` karşılaştırması** son gruptan, yani metindeki son 12 hex haneden (6 bayt)
  başlıyor. v7'de o 6 bayt rastgele.

Aynı anahtar .NET'te sıralı, SQL Server'da rastgele. EF Core'un SQL Server için varsayılan Guid üreteci
(`SequentialGuidValueGenerator`) bunun tersini yapıyor: artan sayacı SQL Server'ın önce baktığı baytlara yazıyor.
`NEWSEQUENTIALID()` de SQL Server'ın sırasıyla artan değer üretiyor.

Her senaryo tabloyu sıfırdan kuruyor ve 10.000 satırı tek tek ekliyor: her satır için yeni bir `DbContext`, bir `Add`
ve bir `SaveChanges`, yani her isteğin tek satır yazdığı bir uygulama. Senaryolar yalnızca anahtarın nereden
geldiğinde ayrılıyor:

| Senaryo | Anahtar |
|---|---|
| 1 | `Id` boş bırakılıyor; EF Core `Add` anında istemcide üretiyor |
| 2 | `Id` boş bırakılıyor; tablonun `DEFAULT NEWSEQUENTIALID()` varsayılanı `INSERT` sırasında üretiyor, EF Core `OUTPUT INSERTED.[Id]` ile geri okuyor |
| 3 | Kurucuda `Id = Guid.NewGuid()` |
| 4 | Kurucuda `Id = Guid.CreateVersion7()` |
| 5 | `Id = Guid.CreateVersion7(an)`; `an` her satırda 1 ms ileri, zaman damgaları kesin artan |

3, 4 ve 5'te laboratuvar değeri kurucuda değil, `Add`'den önce nesne başlatıcısında atıyor. EF Core için ikisi aynı:
`Add` iki durumda da dolu bir `Id` görüyor ve üreteci çalıştırmıyor.

Ölçülen birim "Sayfa": 10.000 eklemeden sonra kümelenmiş indeksin yaprak sayfa sayısı
(`sys.dm_db_index_physical_stats`, `index_level = 0`).

## Kanıt

```text
Senaryo                                                 Sayfa  Beklenen      Süre     Bellek  Sonuç
─────────────────────────────────────────────────────  ──────  ─────────  ───────  ─────────  ─────
1) Id boş bırakıldı, EF Core üretti                       500  = 500      4695 ms   791,3 MB  GEÇTİ
2) Id boş bırakıldı, NEWSEQUENTIALID() varsayılanı        500  = 500      3219 ms   857,4 MB  GEÇTİ
3) Kurucuda Guid.NewGuid()                                737  650–800    3315 ms   784,3 MB  GEÇTİ
4) Kurucuda Guid.CreateVersion7()                         734  650–800    3377 ms   784,3 MB  GEÇTİ
5) Guid.CreateVersion7(an), an her satırda 1 ms ileri     723  650–800    2997 ms   784,3 MB  GEÇTİ
```

Senaryoların arkasında denetimler var; biri tutmazsa laboratuvar istisnayla düşüyor:

- Ölçümden önce: `00000000-0000-0000-0000-000000000001` ile `01000000-0000-0000-0000-000000000000` karşılaştırıldığında
  .NET ikincisini, SQL Server birincisini büyük buluyor. `Guid.CreateVersion7(an)`'ın ilk 12 hex hanesi `an`'ın
  milisaniye cinsinden Unix zamanı, 13. hanesi `7`.
- 1'de EF Core anahtarı `Add` anında, geçici olmayan bir değer olarak üretiyor; 2'de `Add`'den sonra anahtar geçici,
  değer `SaveChanges`'te sunucudan geliyor.
- Her senaryoda tabloda 10.000 satır var.
- 1 ve 2'de `ORDER BY Id` satırları ekleme sırasıyla döndürüyor; 3, 4 ve 5'te döndürmüyor.
- 5'te .NET'in `Guid.CompareTo`'su 10.000 anahtarı üretim sırasıyla diziyor.

## Okuma notları

- **Sıralı anahtar sayfaları doldurdu.** EF Core'un ürettiği anahtar da `NEWSEQUENTIALID()` da SQL Server'ın sırasıyla
  arttı; her ekleme indeksin sonuna düştü, her sayfa 20 satırla dolup bir sonrakine geçildi: 500 sayfa (1, 2).
- **v7, SQL Server'da rastgele anahtar gibi davrandı.** Kurucuda `Guid.CreateVersion7()` atanan tablo, `Guid.NewGuid()`
  atanan tabloyla aynı bantta kaldı: 500 yerine 650–800 sayfa (3, 4). Ortadan bölünen sayfalar yarı boş başlıyor ve
  sonraki eklemeler onları ancak kısmen dolduruyor.
- **Sorun aynı milisaniyede üretilen anahtarlar değil.** Zaman damgaları kesin artan v7 anahtarlar .NET'te 10.000'in
  10.000'ini sırayla dizdi, ama tablo yine 650–800 bandında kaldı (5). SQL Server zaman damgasına, önce baktığı
  rastgele 6 bayt eşit çıkmadıkça hiç bakmıyor.
- **Kurucudaki tek satır EF Core'un üretecini devre dışı bıraktı.** EF Core anahtarı yalnızca değer boşken üretiyor.
  Kurucuda anahtar atandığında, hangi yöntemle atandığından bağımsız olarak, 1'deki sıralı üreteç hiç çalışmıyor.

## Çalıştır

```powershell
dotnet run --project Labs/Lab_59_GuidKeyPages
```

Veritabanı gerekir (bkz. kök README'deki kurulum). Laboratuvar kendi tablosunu (`Lab59_GuidAnahtarlar`) her senaryoda
yeniden kurar ve sonunda siler; tohum verisine dokunmaz. Yaprak sayfa sayısı `sys.dm_db_index_physical_stats`'tan
okunduğu için bağlantının `VIEW DATABASE STATE` yetkisi olmalı.

## Neden bu sayılar sabit

Sıralı senaryoların beklentisi satır boyutundan hesaplanıyor. Her satır 387 bayt: 4 bayt satır başlığı, 16 bayt `Id`,
4 bayt `Sira`, 360 bayt `Icerik` (`nchar(180)`), 2 bayt sütun sayısı, 1 bayt NULL bit eşlemi. Satır başına 2 bayt da
sayfanın yuva dizisine gidiyor. Bir sayfanın 8.096 baytlık veri alanına 20 satır sığıyor, 21'incisi sığmıyor. Satır
sürümlemesi açık bir veritabanında satır başına eklenen 14 bayt da bu sayıyı değiştirmiyor. Anahtar hep arttığında
SQL Server son sayfa dolunca yeni bir sayfa açıyor ve dolu sayfayı bölmüyor: 10.000 / 20 = 500.

Rastgele senaryolar tek bir sayı vermiyor: hangi sayfanın ne zaman bölündüğü anahtarların sırasına bağlı ve o sıra her
koşuda farklı. Beklenti bu yüzden bir bant. B-ağacına rastgele sırayla eklenen anahtarlarda ortadan bölünen sayfalar
ortalama ln 2 ≈ %69 dolulukta dengeye oturuyor; 500 / 0,693 ≈ 721 sayfa. Bant bunun iki yanında, sıralı sayfa sayısının
1,3 ile 1,6 katı: 650–800. İlk koşuda bant aynı gerekçeyle ±%10 alınmıştı (649–793); yazıda anılabilsin diye sınırlar
yuvarlandı, ölçülen sayılara göre daraltılmadı.

Laboratuvar .NET 10.0 ve EF Core 10.0.16 üzerinde 8 kez çalıştırıldı. 1 ve 2 her koşuda 500 verdi; 3, 4 ve 5 her koşuda
farklı bir sayı verdi, hiçbiri 716'nın altına inmedi ve 743'ü geçmedi. Süre ve bellek sütunları denetlenmez ve yazıda
kullanılmaz.
