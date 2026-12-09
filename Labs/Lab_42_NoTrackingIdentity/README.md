# Lab_42 — Kimlik Çözümlemesi: AsNoTracking ve Kopya Örnekler

İlgili yazı: [#42 — Kimlik Çözümlemesi](https://blog.furkantural.com/Home/Post/42)

Bu yazının üç laboratuvarı var. Üçü de konsol uygulaması ve her biri ayrı bir birim ölçüyor:

| Laboratuvar | Ölçülen |
|---|---|
| [Lab_42_StaleReads](../Lab_42_StaleReads) | Veritabanındaki değeri taşımayan yazı |
| [Lab_42_FilteredInclude](../Lab_42_FilteredInclude) | Filtreli `Include` sonrası koleksiyondaki yorum |
| **Lab_42_NoTrackingIdentity** (bu) | Açılır listedeki kategori seçeneği |

## İddia

İlk 1.000 yazı kategorileriyle birlikte tek sorguda okunuyor
(`Include(b => b.BlogCategories).ThenInclude(bc => bc.Category)`): 2.005 yazı–kategori bağlantısı, 10
farklı kategori. Filtre için bir açılır liste bu yazıların kategorilerinden kuruluyor:

```csharp
yazilar.SelectMany(b => b.BlogCategories).Select(bc => bc.Category).Distinct()
```

Değişen şey sorgunun kimlik çözümlemesi yapıp yapmadığı. Ölçülen şey listedeki seçenek sayısı.

## Kanıt

```text
Senaryo                                            Seçenek  Beklenen      Süre     Bellek  Sonuç
─────────────────────────────────────────────────  ───────  ─────────  ───────  ─────────  ─────
1) İzlenen sorgu, Distinct()                            10  = 10        215 ms    12,7 MB  GEÇTİ
2) AsNoTracking, Distinct()                          2.005  = 2005       61 ms     6,6 MB  GEÇTİ
3) AsNoTrackingWithIdentityResolution, Distinct()       10  = 10         95 ms     9,5 MB  GEÇTİ
4) AsNoTracking, DistinctBy(c => c.Id)                  10  = 10         53 ms     5,9 MB  GEÇTİ
5) Projeksiyon, Distinct() SQL'de                       10  = 10          9 ms     278 KB  GEÇTİ
```

Okuma notları:

- **1, izlenen sorgu.** Aynı kategori 2.005 satırda geçiyor; her satır izlenen tek örneğe çözüldü.
  10 örnek, 10 seçenek.
- **2, `AsNoTracking`.** İzlenmeyen sorgu kimlik çözümlemesi yapmaz: her bağlantı satırı yeni bir
  `Category` örneği kurdu. `Category` `Equals`'ı ezmediği için `Distinct()` referansları karşılaştırdı
  ve hiçbirini birleştirmedi. Açılır listede 10 yerine 2.005 seçenek. Sorgu hatası yok, istisna yok;
  yanlış olan yalnızca ekrandaki liste.
- **3, `AsNoTrackingWithIdentityResolution`.** Sorgu kendi sonucu içinde kimlik çözümlemesi yapar ama
  sonuçları izlemeye almaz. 10 seçenek; context'in izlediği kayıt 0.
- **4, kodda düzeltme.** Örnekler yine ayrı ayrı kuruldu; liste `DistinctBy(c => c.Id)` ile anahtara
  göre tekilleştirildi: 10.
- **5, listeyi veritabanına kurdurmak.** `BlogCategories`'ten `{ Id, Name }` projeksiyonu ve SQL'de
  `DISTINCT`. Ne yazı ne bağlantı belleğe geldi: 10.

## Çalıştır

```powershell
dotnet user-secrets set "ConnectionStrings:LabsConnection" "<baglanti-dizesi>" --project .
dotnet run
```

## Neden bu sayılar sabit

Laboratuvar veri değiştirmez. 2.005 bağlantı ve 10 farklı kategori, tohumdan bağımsız iki sorguyla
okunur ve beklentiye o sayılar konur. Tohum her yazıya 1–3 kategori verdiğinde bağlantı sayısı 1.000
ile 3.000 arasında kalmalı ve 10 kategorinin hepsi kullanılmış olmalı; tutmazsa laboratuvar başlamadan
fırlatır.

Beklentiler ölçümden değil şu gerekçeden gelir ve koda gömülüdür:

- izlenen sorgu ve `AsNoTrackingWithIdentityResolution` her anahtar için tek örnek kurar → 10
- `AsNoTracking` her satır için yeni örnek kurar; `Distinct()` referans eşitliği kullanır → bağlantı
  sayısı, 2.005
- anahtara göre ya da SQL'de tekilleştirme örneklere bakmaz → 10

Kurulumun gerçekten kurulduğu da denetlenir. Her okuma tek komut göndermeli, 1.000 yazı ve 2.005
bağlantı döndürmeli. İzlenen sorgudan sonra context'te izlenen kayıt bulunmalı; izlenmeyen sorgulardan
ve projeksiyondan sonra bulunmamalı. Herhangi biri tutmazsa laboratuvar fırlatır.

Süre ve bellek sütunları denetlenmez ve yazıda kullanılmaz. Laboratuvar son hâliyle üst üste beş
kez koşturuldu ve beşinde de aynı sayıları verdi.
