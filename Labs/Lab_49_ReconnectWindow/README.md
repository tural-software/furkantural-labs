# Lab_49 — Yeniden Bağlanma: Kesinti Sırasında Gönderilen 10 Mesajdan Kaçı Ulaştı

İlgili yazı: [#49 — SignalR Yeniden Bağlanma](https://blog.furkantural.com/Home/Post/49)

Bu yazının iki laboratuvarı var. İkisi de bir SignalR istemcisinin eline geçen mesajı sayıyor ama farklı bir anı
ölçüyor:

| Laboratuvar | Soru |
|---|---|
| **Lab_49_ReconnectWindow** (bu) | Bağlantı yokken gönderilen mesajlardan kaçı, bağlantı geri gelince ulaşıyor |
| [Lab_49_ReconnectGroups](../Lab_49_ReconnectGroups) | Bağlantı geri geldikten sonra gruba ve kullanıcıya gönderilen mesajlardan kaçı ulaşıyor |

## İddia

Laboratuvar aynı süreçte üç şey kuruyor:

- Kestrel üzerinde bir SignalR hub'ı (`/sohbet` ve stateful reconnect açık `/durumlu`). Kullanıcı kimliğini sorgu
  dizesinden alan bir `IUserIdProvider` kayıtlı.
- Hub ile istemci arasında bir TCP vekili. Vekil açık bağlantıları RST ile koparıyor; kesinti süresince yeni
  bağlantıları ya **bekletiyor** (kapı açılınca devam ettiriyor) ya da **reddediyor**.
- .NET SignalR istemcisi; yalnız WebSockets, yeniden bağlanma denemeleri arasında 50 ms.

Her senaryoda istemci bağlanıyor, vekil bağlantıyı koparıyor, sunucu bağlantı yokken istemciye 10 mesaj gönderiyor,
sonra vekil yeniden açılıyor. Ölçülen birim "Mesaj": bu 10 mesajdan istemcinin eline geçen. Mesajlar ayrıca
sunucudaki bir posta kutusuna yazılıyor; istemci aldığı her mesajı `Okundu` ile işaretliyor.

## Kanıt

```text
Senaryo                                                                 Mesaj  Beklenen      Süre     Bellek  Sonuç
─────────────────────────────────────────────────────────────────────  ──────  ─────────  ───────  ─────────  ─────
1) Kesinti yok — mesajlar bağlıyken gönderildi                             10  = 10        200 ms     1,3 MB  GEÇTİ
2) WithAutomaticReconnect — Clients.User                                    0  = 0          75 ms     1,0 MB  GEÇTİ
3) WithAutomaticReconnect — Clients.All                                     0  = 0          60 ms     572 KB  GEÇTİ
4) WithAutomaticReconnect + OnConnectedAsync okunmamışları gönderiyor      10  = 10         62 ms     355 KB  GEÇTİ
5) WithAutomaticReconnect + Reconnected'da kaçırılanları iste              10  = 10         75 ms     495 KB  GEÇTİ
6) WithStatefulReconnect — kesinti bağlantıyı bekletiyor                   10  = 10         15 ms     268 KB  GEÇTİ
7) WithStatefulReconnect — kesinti sırasında bağlantı reddediliyor          0  = 0          62 ms     356 KB  GEÇTİ
```

Her senaryoda laboratuvar şunları da ölçüyor:

| Senaryo | Kesinti | `ConnectionId` | `Reconnecting` / `Reconnected` |
|---|---|---|---|
| 1 | yok | — | — |
| 2–5 | bekletiyor | yeni | tetiklendi |
| 6 | bekletiyor | aynı | tetiklenmedi |
| 7 | reddediyor | yeni | tetiklendi |

Okuma notları:

- **2 ve 3, kesintide gönderilen mesaj kimseye gitmedi.** Laboratuvar mesajları, sunucu eski bağlantının
  `OnDisconnectedAsync`'ini çalıştırdıktan sonra gönderiyor. O an kullanıcının hiç bağlantısı yok; `Clients.User`
  da `Clients.All` da o an bağlı olanlara gidiyor. İstemci yeni bir `ConnectionId` ile döndü ama 10 mesajın hiçbirini
  almadı. Sunucudaki `SendAsync` çağrıları hata vermeden tamamlandı; atsalardı senaryo düşer ve süreç 1 ile biterdi.
- **4 ve 5, kurtarma uygulamanın işi.** İkisinde de mesaj zaten kalıcı bir yere (posta kutusu) yazılmıştı:
  - 4'te yeni bağlantının `OnConnectedAsync`'i kutudaki okunmamış mesajları `Clients.Caller` ile gönderdi.
  - 5'te istemci `Reconnected` olayında son aldığı numarayı verip sonrakileri bir hub metoduyla (`Kacirilanlar`)
    istedi.
- **6, stateful reconnect kısa kesintiyi görünmez yaptı.** Sunucuda `AllowStatefulReconnects = true`, istemcide
  `WithStatefulReconnect()`. İstemci aynı `ConnectionId` ile devam etti, 10 mesajın 10'u ulaştı ve `Reconnecting` ile
  `Reconnected` olayları hiç tetiklenmedi. Belge `AllowStatefulReconnects`'i "resume a connection with the same
  connection ID after a temporary network interruption" diye tanımlıyor; verinin sunucuda ve istemcide geçici olarak
  arabelleğe alındığını ve alınan mesajların onaylandığını söylüyor.
- **7, aynı ayar kesinti uzayıp bağlantılar reddedilince yetmedi.** İstemci kaldığı yerden devam edemedi:
  `Reconnecting` tetiklendi, yeni bir `ConnectionId` ile döndü ve 10 mesajın hiçbiri ulaşmadı. Belge stateful
  reconnect'in başarısız olunca ne yaptığını söylemiyor; buradaki davranış ölçülen davranış.

## Çalıştır

```powershell
dotnet run --project Labs\Lab_49_ReconnectWindow
```

Laboratuvar veritabanı kullanmaz; hub, vekil ve istemci aynı süreçte, yalnız `127.0.0.1` üzerinde çalışır. Beklenti
tutmazsa süreç 1 ile biter.

## Neden bu sayılar sabit

- Laboratuvar 20 kez çalıştırıldı ve her seferinde aynı sayıları verdi.
- Kesinti zamana bırakılmıyor; her adım bir olayı bekliyor:
  - mesajlardan önce istemcinin `Reconnecting` olayı ve sunucunun `OnDisconnectedAsync`'i (stateful senaryolarda
    yalnız ilki, 6'da hiçbiri);
  - vekil açıldıktan sonra istemcinin `Reconnected` olayı ve sunucunun yeni `OnConnectedAsync`'i.
- Sayım bir işaret mesajıyla kapanıyor. Sunucu işareti istemciye ulaşana kadar 100 ms arayla yeniden gönderiyor;
  aynı bağlantıdaki mesajlar sırayla geldiği için işaret geldiğinde ondan önce gönderilen her mesaj ya gelmiş ya da
  kaybolmuş oluyor.
- Her senaryo yeni bir kullanıcı ve yeni bir vekil kullanıyor.
- Mesaj sayısının yanında laboratuvar şunları da doğruluyor; biri tutmazsa senaryo hata verir:
  - `ConnectionId`'nin değişip değişmediği (yukarıdaki tablo);
  - `Reconnecting` / `Reconnected` olaylarının tetiklenip tetiklenmediği (yukarıdaki tablo).
