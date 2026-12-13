# Lab_49 — Yeniden Bağlanma: Geri Gelen Bağlantıya Gönderilen 10 Mesajdan Kaçı Ulaştı

İlgili yazı: [#49 — SignalR Yeniden Bağlanma](https://blog.furkantural.com/Home/Post/49)

Bu yazının iki laboratuvarı var. İkisi de bir SignalR istemcisinin eline geçen mesajı sayıyor ama farklı bir anı
ölçüyor:

| Laboratuvar | Soru |
|---|---|
| [Lab_49_ReconnectWindow](../Lab_49_ReconnectWindow) | Bağlantı yokken gönderilen mesajlardan kaçı, bağlantı geri gelince ulaşıyor |
| **Lab_49_ReconnectGroups** (bu) | Bağlantı geri geldikten sonra gruba ve kullanıcıya gönderilen mesajlardan kaçı ulaşıyor |

## İddia

Düzenek Lab_49_ReconnectWindow'dakinin aynısı:

- aynı süreçte Kestrel üzerinde bir hub (`/oda` ve stateful reconnect açık `/durumlu`);
- bağlantıyı RST ile koparan, kesinti süresince yeni bağlantıları bekleten ya da reddeden bir TCP vekili;
- yalnız WebSockets kullanan .NET SignalR istemcisi.

Her senaryoda istemci bağlanıp bir gruba katılıyor. Vekil bağlantıyı koparıp yeniden açıyor; bağlantı geri geldikten
**sonra** sunucu 10 mesaj gönderiyor, çoğunda `Clients.Group` ile. Ölçülen birim "Mesaj": bu 10 mesajdan istemcinin
eline geçen.

## Kanıt

```text
Senaryo                                                              Mesaj  Beklenen      Süre     Bellek  Sonuç
──────────────────────────────────────────────────────────────────  ──────  ─────────  ───────  ─────────  ─────
1) Kesinti yok — Clients.Group                                          10  = 10        199 ms     1,3 MB  GEÇTİ
2) WithAutomaticReconnect — Clients.Group                                0  = 0          73 ms     741 KB  GEÇTİ
3) WithAutomaticReconnect — Clients.User                                10  = 10         59 ms     578 KB  GEÇTİ
4) WithAutomaticReconnect + Reconnected'da gruba yeniden katıl          10  = 10         63 ms     326 KB  GEÇTİ
5) WithAutomaticReconnect + OnConnectedAsync gruba ekliyor              10  = 10         61 ms     436 KB  GEÇTİ
6) WithStatefulReconnect — kesinti bağlantıyı bekletiyor                10  = 10         17 ms     257 KB  GEÇTİ
7) WithStatefulReconnect — kesinti sırasında bağlantı reddediliyor       0  = 0          75 ms     464 KB  GEÇTİ
```

Her senaryoda laboratuvar şunları da ölçüyor:

| Senaryo | Kesinti | `ConnectionId` | `Reconnecting` / `Reconnected` |
|---|---|---|---|
| 1 | yok | — | — |
| 2–5 | bekletiyor | yeni | tetiklendi |
| 6 | bekletiyor | aynı | tetiklenmedi |
| 7 | reddediyor | yeni | tetiklendi |

Okuma notları:

- **2, istemci döndü ama gruba gönderilen hiçbir şeyi almadı.** Grup üyeliği `ConnectionId`'ye bağlı. Otomatik yeniden
  bağlanma sunucu için yepyeni bir bağlantı ve üyelik yeni bağlantıya geçmedi. Belge de bunu söylüyor: "Group
  membership isn't preserved when a connection reconnects."
- **3, aynı kesintide `Clients.User` 10'un 10'unu iletti.** Kullanıcı kimliği `IUserIdProvider`'dan geliyor ve yeni
  bağlantıda da aynı.
- **4 ve 5, gruba yeniden katılmanın iki yolu.**
  - 4'te istemci `Reconnected` olayında `GrubaKatil`'i yeniden çağırdı.
  - 5'te istemci gruba hiç kendisi katılmıyor; sunucu her bağlantının `OnConnectedAsync`'inde onu gruba ekliyor.
    İstemci tarafında kod gerekmiyor.
- **6 ve 7, stateful reconnect ancak bağlantıyı kaldığı yerden sürdürebilirse üyeliği koruyor.**
  - 6'da aynı `ConnectionId` ile devam etti ve grup üyeliği yerindeydi.
  - 7'de kesinti sırasında bağlantılar reddedildi; istemci yeni bir `ConnectionId` ile döndü ve 2'deki duruma düştü.

## Çalıştır

```powershell
dotnet run --project Labs\Lab_49_ReconnectGroups
```

Laboratuvar veritabanı kullanmaz; hub, vekil ve istemci aynı süreçte, yalnız `127.0.0.1` üzerinde çalışır. Beklenti
tutmazsa süreç 1 ile biter.

## Neden bu sayılar sabit

- Laboratuvar 20 kez çalıştırıldı ve her seferinde aynı sayıları verdi.
- Mesajlar ancak bağlantı geri geldikten sonra gönderiliyor. Laboratuvar önce bunun gerçekleştiğini bekliyor:
  - stateful olmayan senaryolarda istemcinin `Reconnected` olayını (4'te gruba yeniden katılma bu olayın içinde
    bitiyor) ve sunucunun yeni `OnConnectedAsync`'ini;
  - 6'da bir işaret mesajının istemciye ulaşmasını.
- Sayım bir işaret mesajıyla kapanıyor; aynı bağlantıdaki mesajlar sırayla geldiği için işaret geldiğinde ondan önce
  gönderilen her mesaj ya gelmiş ya da kaybolmuş oluyor.
- Her senaryo yeni bir kullanıcı, yeni bir grup ve yeni bir vekil kullanıyor.
- Mesaj sayısının yanında laboratuvar `ConnectionId`'nin değişip değişmediğini ve `Reconnecting` / `Reconnected`
  olaylarının tetiklenip tetiklenmediğini de doğruluyor; biri tutmazsa senaryo hata verir.
