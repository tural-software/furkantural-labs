# Lab_53 — Contains ile Id Listesi: Aynı Sorgu SQL Server'ın Plan Önbelleğinde Kaç Kayıt Bıraktı

İlgili yazı: [#53 — Contains ile Id Listesi](https://blog.furkantural.com/Home/Post/53)

Bu yazının dört laboratuvarı var. Dördü de `Where(y => ids.Contains(y.Id))` sorgusunun EF Core 10'da SQL'e nasıl
çevrildiğine bakıyor ama farklı şeyi sayıyor:

| Laboratuvar | Soru |
|---|---|
| [Lab_53_CollectionTexts](../Lab_53_CollectionTexts) | Aynı sorgu için EF Core kaç farklı SQL metni gönderiyor |
| **Lab_53_CollectionPlans** (bu) | Bu metinler SQL Server'ın plan önbelleğinde kaç kayıt bırakıyor |
| [Lab_53_CollectionParameters](../Lab_53_CollectionParameters) | Tek bir sorgu için kaç parametre gidiyor; liste ne zaman tek JSON parametresine dönüyor |
| [Lab_53_CollectionSqlCache](../Lab_53_CollectionSqlCache) | Aynı sorgunun 100 çalıştırmasında EF Core SQL'i kaç kez üretiyor |

## İddia

Laboratuvar SQL Server'da kendi tablosunu (`Lab53_PlanYazilari`, 3.000 satır) kuruyor ve bitince kaldırıyor;
tohum verisine dokunmuyor. Her senaryo aynı LINQ sorgusunu en fazla 100 elemanlı Id listeleriyle çalıştırıyor.
Sorgu `TagWith` ile o koşuya ve o senaryoya özgü bir etiket taşıyor; etiket SQL metninin başına yorum olarak
yazılıyor. Senaryo bitince laboratuvar `sys.dm_exec_cached_plans` ile `sys.dm_exec_sql_text`'i birleştirip metni
bu etiketi taşıyan kayıtları sayıyor. Ölçülen birim "Plan": SQL Server'ın plan önbelleğinde o senaryonun sorgu
metinleri için açtığı kayıt.

## Kanıt

```text
Senaryo                                                                         Plan  Beklenen      Süre     Bellek  Sonuç
────────────────────────────────────────────────────────────────────────────  ──────  ─────────  ───────  ─────────  ─────
1) EF Core 10 varsayılanı, uzunluğu 1'den 100'e 100 liste                         15  = 15        196 ms    11,4 MB  GEÇTİ
2) EF Core 10 varsayılanı, 7 elemanlı 100 farklı liste                             1  = 1         106 ms     3,6 MB  GEÇTİ
3) UseParameterizedCollectionMode(Parameter), uzunluğu 1'den 100'e 100 liste       1  = 1          75 ms     2,9 MB  GEÇTİ
4) UseParameterizedCollectionMode(Constant), uzunluğu 1'den 100'e 100 liste      100  = 100       189 ms     4,1 MB  GEÇTİ
```

## Okuma notları

- **SQL Server her farklı metne ayrı bir kayıt açıyor.** Sayılar [Lab_53_CollectionTexts](../Lab_53_CollectionTexts)'in
  aynı senaryolarda saydığı metinlerle birebir aynı: 15, 1, 1, 100. Değerler parametrede kaldığı sürece aynı
  metnin 100 çalıştırması tek kaydı kullandı (2).
- **`Constant`'ın 100 metni 100 kayıt.** Değerleri metne yazılan 100 sorgunun her biri için önbellekte etiketi
  taşıyan ayrı bir kayıt var (4).
- **Bu laboratuvar 100 elemanı aşan listeleri saymıyor.** İlk tasarımda uzunluğu 1'den 2.100'e giden 2.100 liste
  burada da sayılıyordu ve 81 metne karşı 81 kayıt bekleniyordu. Sayı 81'in altında kaldı ve koşudan koşuya
  değişti: binlerce parametreli planlar büyük ve SQL Server bellek baskısında önbellekten çıkarıyor. Önbellekte o
  an kalan kayıt sayısı kanıt olamayacağı için o aralığın metinleri istemci tarafında,
  [Lab_53_CollectionTexts](../Lab_53_CollectionTexts)'te sayılıyor.
- **Ölçüm yetki istiyor.** Plan önbelleği görünümleri `VIEW SERVER STATE` izni gerektirir.

## Çalıştır

```powershell
dotnet run --project Labs/Lab_53_CollectionPlans
```

SQL Server gerekir; bağlantı dizesi `ConnectionStrings:LabsConnection` (user-secrets ya da
`FTLABS_ConnectionStrings__LabsConnection`). Bağlanan hesabın `VIEW SERVER STATE` izni olmalı. Laboratuvar kendi
tablosunu kurar ve bitince kaldırır.

## Neden bu sayılar sabit

Senaryolar en fazla 100 elemanlı listelerle çalışıyor; bu boyuttaki planlar bu koşularda önbellekten çıkarılmadı.
Etiket her koşuda yeni bir GUID taşıdığı için önceki koşuların kayıtları sayıya karışmıyor. SQL Server 2022 (16.0,
uyumluluk seviyesi 160, "optimize for ad hoc workloads" kapalı) ve EF Core 10.0.16 üzerinde laboratuvar 20 kez
çalıştırıldı ve 20'sinde de aynı dört sayıyı verdi.
