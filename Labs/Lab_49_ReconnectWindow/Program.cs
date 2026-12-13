using FurkanTural_Labs_Application.Diagnostics;
using Lab_49_ReconnectWindow;
using Microsoft.AspNetCore.SignalR;

const int MesajSayisi = 10;
var numaralar = Enumerable.Range(1, MesajSayisi).ToArray();

await using var sunucu = await Sunucu.BaslatAsync();

var report = new LabReport(
    title: "Lab_49 — Yeniden bağlanma: kesinti sırasında gönderilen 10 mesajdan kaçı ulaştı",
    claim: "Her senaryoda bir SignalR istemcisi süreç içindeki bir TCP vekili üzerinden hub'a bağlanıyor. Vekil " +
           "bağlantıyı koparıyor; bağlantı yokken sunucu istemciye 10 mesaj gönderiyor; sonra vekil yeniden açılıyor. " +
           "Ölçülen şey, bu 10 mesajdan istemcinin eline geçen.",
    metric: "Mesaj");

await report.MeasureAsync(
    "1) Kesinti yok — mesajlar bağlıyken gönderildi",
    Expectation.Exactly(MesajSayisi),
    () => OlcAsync(new Senaryo()),
    note: "Kontrol: aynı düzenek, kesintisiz.");

await report.MeasureAsync(
    "2) WithAutomaticReconnect — Clients.User",
    Expectation.Exactly(0),
    () => OlcAsync(new Senaryo { Kesinti = Kesinti.Bekletir, YeniKimlik = true }),
    note: "Sunucu bağlantının düştüğünü gördükten sonra kullanıcının hiç bağlantısı yoktu; mesajlar kimseye " +
          "gitmedi. İstemci yeni bir ConnectionId ile döndü.");

await report.MeasureAsync(
    "3) WithAutomaticReconnect — Clients.All",
    Expectation.Exactly(0),
    () => OlcAsync(new Senaryo { Kesinti = Kesinti.Bekletir, Herkese = true, YeniKimlik = true }),
    note: "Yayın da o an bağlı olanlara gidiyor.");

await report.MeasureAsync(
    "4) WithAutomaticReconnect + OnConnectedAsync okunmamışları gönderiyor",
    Expectation.Exactly(MesajSayisi),
    () => OlcAsync(new Senaryo { Kesinti = Kesinti.Bekletir, Okunmamis = true, YeniKimlik = true }),
    note: "Mesajlar kalıcı kutuya da yazılıyor. Yeni bağlantının OnConnectedAsync'i okunmamış olanları gönderdi.");

await report.MeasureAsync(
    "5) WithAutomaticReconnect + Reconnected'da kaçırılanları iste",
    Expectation.Exactly(MesajSayisi),
    () => OlcAsync(new Senaryo { Kesinti = Kesinti.Bekletir, KacirilanlariIste = true, YeniKimlik = true }),
    note: "İstemci Reconnected olayında son aldığı numarayı verip sonrakileri bir hub metoduyla istedi.");

await report.MeasureAsync(
    "6) WithStatefulReconnect — kesinti bağlantıyı bekletiyor",
    Expectation.Exactly(MesajSayisi),
    () => OlcAsync(new Senaryo { Durumlu = true, Kesinti = Kesinti.Bekletir, YeniKimlik = false, OlayVar = false }),
    note: "Aynı ConnectionId ile devam etti ve 10 mesajın 10'u ulaştı. Reconnecting ve Reconnected olayları " +
          "tetiklenmedi.");

await report.MeasureAsync(
    "7) WithStatefulReconnect — kesinti sırasında bağlantı reddediliyor",
    Expectation.Exactly(0),
    () => OlcAsync(new Senaryo { Durumlu = true, Kesinti = Kesinti.Reddeder, YeniKimlik = true }),
    note: "İstemci kaldığı yerden devam edemedi: Reconnecting tetiklendi ve yeni bir ConnectionId ile döndü.");

return report.Print();

async Task<int> OlcAsync(Senaryo senaryo)
{
    var kullanici = "k" + Guid.NewGuid().ToString("N")[..8];

    await using var vekil = new Vekil(sunucu.Port);
    vekil.Baslat();

    await using var istemci = Istemci.Olustur(vekil.Port, kullanici, senaryo.Durumlu, senaryo.Okunmamis, senaryo.KacirilanlariIste);
    await istemci.Baglanti.StartAsync();
    await HubOlaylari.BekleAsync(kullanici, "baglandi");
    var ilkKimlik = istemci.Baglanti.ConnectionId;

    if (senaryo.Kesinti is { } kesinti)
    {
        vekil.Kes(kesinti);
        if (senaryo.OlayVar)
            await istemci.YenidenBaglaniyor.Task.WaitAsync(TimeSpan.FromSeconds(15));
        if (!senaryo.Durumlu)
            await HubOlaylari.BekleAsync(kullanici, "koptu");
    }

    foreach (var no in numaralar)
        await sunucu.GonderAsync(kullanici, no, senaryo.Herkese);

    if (senaryo.Kesinti is not null)
    {
        vekil.Ac();
        if (senaryo.OlayVar)
        {
            await istemci.YenidenBaglandi.Task.WaitAsync(TimeSpan.FromSeconds(15));
            await HubOlaylari.BekleAsync(kullanici, "baglandi");
        }
    }

    await istemci.IsaretBekleAsync(jeton => sunucu.Hub.Clients.User(kullanici).SendAsync("Isaret", jeton));

    var yeniKimlik = istemci.Baglanti.ConnectionId != ilkKimlik;
    if (senaryo.Kesinti is not null && yeniKimlik != senaryo.YeniKimlik)
        throw new InvalidOperationException($"ConnectionId {(senaryo.YeniKimlik ? "değişmeliydi" : "aynı kalmalıydı")}.");

    var olayOldu = istemci.YenidenBaglaniyor.Task.IsCompleted || istemci.YenidenBaglandi.Task.IsCompleted;
    if (senaryo.Kesinti is not null && olayOldu != senaryo.OlayVar)
        throw new InvalidOperationException($"Reconnecting/Reconnected olayları {(senaryo.OlayVar ? "tetiklenmeliydi" : "tetiklenmemeliydi")}.");

    return istemci.Sayi(numaralar);
}

sealed record Senaryo
{
    public bool Durumlu { get; init; }
    public Kesinti? Kesinti { get; init; }
    public bool Herkese { get; init; }
    public bool Okunmamis { get; init; }
    public bool KacirilanlariIste { get; init; }
    public bool YeniKimlik { get; init; }
    public bool OlayVar { get; init; } = true;
}
