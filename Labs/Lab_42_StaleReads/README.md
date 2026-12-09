# Lab_42 — Kimlik Çözümlemesi: Bayat Okuma

İlgili yazı: [#42 — Kimlik Çözümlemesi](https://blog.furkantural.com/Home/Post/42)

Bu yazının üç laboratuvarı var. Üçü de konsol uygulaması ve her biri ayrı bir birim ölçüyor:

| Laboratuvar | Ölçülen |
|---|---|
| **Lab_42_StaleReads** (bu) | Veritabanındaki değeri taşımayan yazı |
| [Lab_42_FilteredInclude](../Lab_42_FilteredInclude) | Filtreli `Include` sonrası koleksiyondaki yorum |
| [Lab_42_NoTrackingIdentity](../Lab_42_NoTrackingIdentity) | Açılır listedeki kategori seçeneği |

## İddia

Bir context ilk 100 yazıyı izlenen bir sorguyla okuyor. Ardından başka bir context, aynı veritabanı
bağlantısında ve aynı transaction içinde, bu yazıların okunma sayacını (`ViewCount`) 1.000 artırıyor.
İlk context yazılara yeniden ulaşıyor. Değişen şey ulaşma yolu: aynı sorgu, `FindAsync`,
`AsNoTracking`, projeksiyon, `ReloadAsync`, `ChangeTracker.Clear()`, yeni context. Ölçülen şey, dönen
100 yazıdan kaçının veritabanındaki sayacı taşımadığı.

## Kanıt

```text
Senaryo                                                Bayat  Beklenen      Süre     Bellek  Sonuç
────────────────────────────────────────────────────  ──────  ─────────  ───────  ─────────  ─────
1) Aynı context, aynı sorgu yeniden                      100  = 100       126 ms     5,4 MB  GEÇTİ
2) Aynı context, FindAsync ile tek tek                   100  = 100        58 ms     1,3 MB  GEÇTİ
3) Aynı context, AsNoTracking ile                          0  = 0          55 ms     857 KB  GEÇTİ
4) Aynı context, Select ile projeksiyon                    0  = 0          15 ms     685 KB  GEÇTİ
5) Aynı context, her kayda Entry.ReloadAsync()             0  = 0         107 ms     6,8 MB  GEÇTİ
6) Aynı context, ChangeTracker.Clear() ve aynı sorgu       0  = 0          15 ms     783 KB  GEÇTİ
7) Yeni context, aynı sorgu                                0  = 0          29 ms     1,5 MB  GEÇTİ
```

Okuma notları:

- **1, kimlik çözümlemesinin kendisi.** Sorgu veritabanına gitti ve yeni sayaçları içeren 100 satırı
  okudu. EF her satırın anahtarını izlenen kayıtlarda buldu ve elindeki örneği döndürdü. Okuduğu
  değerleri o örneğe yazmadı: 1 komut, 100 bayat yazı. EF Core'da izlenen bir kaydı sorgu sırasında
  veritabanı değerleriyle tazeleyen bir sorgu seçeneği yoktur.
- **2, sorgu bile gitmiyor.** `FindAsync` önce izlenen kayıtlara bakar ve bulursa veritabanına gitmez.
  100 çağrı, 0 komut, 100 bayat yazı.
- **3 ve 4, aynı context'te iki değer.** `AsNoTracking` yeni örnekler kurar; projeksiyon varlık
  döndürmediği için kimlik çözümlemesine hiç girmez. İkisinin de döndürdüğü değerler taze. Ama
  context'in izlediği 100 örnek hâlâ eski sayacı taşıyor. Aynı yazı aynı context'te iki ayrı değerle
  duruyor; laboratuvar bunu her iki senaryoda ayrıca denetler.
- **5, tazelemenin bedeli.** `Entry(x).ReloadAsync()` kaydı kendi `SELECT`'iyle yeniden okur ve
  değerlerin üzerine yazar: 100 kayıt için 100 komut. Kayıtta kaydedilmemiş değişiklik varsa onlar da
  gider; kayıt `Unchanged` durumuna döner.
- **6 ve 7, defteri boşaltmak.** `ChangeTracker.Clear()` izlenen bütün kayıtları bırakır; aynı sorgu
  yeni örnekler kurar. Yeni context de aynı sonucu verir: izlenen kayıt defteri boş başlar. Kısa ömürlü
  context'in, yani her iş birimine yeni context açmanın kazandırdığı şey budur.

## Çalıştır

```powershell
dotnet user-secrets set "ConnectionStrings:LabsConnection" "<baglanti-dizesi>" --project .
dotnet run
```

## Neden bu sayılar sabit

Her senaryo `DataSandbox.RollbackAsync` içinde çalışır. Güncellemeyi yapan ikinci context ilk context'in
bağlantısını ve transaction'ını paylaşır (`UseSqlServer(DbConnection)` + `UseTransaction`). Böylece
güncelleme aynı bağlantıdan görünür ve senaryo sonunda geri alınır; tohum bozulmaz.

Beklentiler ölçümden değil şu gerekçeden gelir ve koda gömülüdür:

- izlenen bir kayıt sorgu sonucunda yeniden görüldüğünde EF elindeki örneği döndürür ve değerlerine
  dokunmaz → dönen 100 yazının 100'ü bayat
- `FindAsync` izlenen kaydı bulduğunda veritabanına gitmez → 100
- izlenmeyen sorgu, projeksiyon, `ReloadAsync`, `Clear()` sonrası sorgu ve yeni context değerleri
  satırdan okur → 0

Kurulumun gerçekten kurulduğu da denetlenir. İlk okuma ve her yeniden okuma tam 100 yazı döndürmeli.
Güncelleme 100 satıra dokunmalı ve ilk okunan değerlerin hiçbiri veritabanındaki değere eşit
kalmamalı. Her yolun gönderdiği komut sayısı beklenenle aynı olmalı: aynı sorgu 1, `FindAsync` 0,
`AsNoTracking` 1, projeksiyon 1, `ReloadAsync` 100, `Clear()` sonrası 1, yeni context 1. 3 ve 4'te
izlenen örneklerin hâlâ bayat kalmış olması gerekir. Herhangi biri tutmazsa laboratuvar fırlatır.

Süre ve bellek sütunları denetlenmez ve yazıda kullanılmaz. Laboratuvar son hâliyle üst üste beş
kez koşturuldu ve beşinde de aynı sayıları verdi.
