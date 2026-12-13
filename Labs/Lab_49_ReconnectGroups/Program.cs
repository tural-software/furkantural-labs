using FurkanTural_Labs_Application.Diagnostics;
using Lab_49_ReconnectGroups;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;

const int MesajSayisi = 10;
var numaralar = Enumerable.Range(1, MesajSayisi).ToArray();

await using var sunucu = await Sunucu.BaslatAsync();

var report = new LabReport(
    title: "Lab_49 — Yeniden bağlanma: geri gelen bağlantıya gönderilen 10 mesajdan kaçı ulaştı",
    claim: "Her senaryoda bir SignalR istemcisi süreç içindeki bir TCP vekili üzerinden hub'a bağlanıp bir gruba " +
           "katılıyor. Vekil bağlantıyı koparıp yeniden açıyor; bağlantı geri geldikten sonra sunucu 10 mesaj " +
           "gönderiyor. Ölçülen şey, bu 10 mesajdan istemcinin eline geçen.",
    metric: "Mesaj");

await report.MeasureAsync(
    "1) Kesinti yok — Clients.Group",
    Expectation.Exactly(MesajSayisi),
    () => OlcAsync(new Senaryo()),
    note: "Kontrol: aynı düzenek, kesintisiz.");

await report.MeasureAsync(
    "2) WithAutomaticReconnect — Clients.Group",
    Expectation.Exactly(0),
    () => OlcAsync(new Senaryo { Kesinti = Kesinti.Bekletir, YeniKimlik = true }),
    note: "İstemci yeni bir ConnectionId ile döndü; grup üyeliği yeni bağlantıya geçmedi.");

await report.MeasureAsync(
    "3) WithAutomaticReconnect — Clients.User",
    Expectation.Exactly(MesajSayisi),
    () => OlcAsync(new Senaryo { Kesinti = Kesinti.Bekletir, KullaniciyaGonder = true, YeniKimlik = true }),
    note: "Kullanıcı kimliği yeni bağlantıda da aynı; mesajlar ona gitti.");

await report.MeasureAsync(
    "4) WithAutomaticReconnect + Reconnected'da gruba yeniden katıl",
    Expectation.Exactly(MesajSayisi),
    () => OlcAsync(new Senaryo { Kesinti = Kesinti.Bekletir, YenidenKatil = true, YeniKimlik = true }),
    note: "İstemci Reconnected olayında GrubaKatil'i yeniden çağırdı.");

await report.MeasureAsync(
    "5) WithAutomaticReconnect + OnConnectedAsync gruba ekliyor",
    Expectation.Exactly(MesajSayisi),
    () => OlcAsync(new Senaryo { Kesinti = Kesinti.Bekletir, SunucuEkler = true, YeniKimlik = true }),
    note: "Grubu sunucu her bağlantıda kendisi ekliyor; yeni bağlantı da gruba girdi.");

await report.MeasureAsync(
    "6) WithStatefulReconnect — kesinti bağlantıyı bekletiyor",
    Expectation.Exactly(MesajSayisi),
    () => OlcAsync(new Senaryo { Durumlu = true, Kesinti = Kesinti.Bekletir, YeniKimlik = false, OlayVar = false }),
    note: "Aynı ConnectionId ile devam etti; grup üyeliği yerinde.");

await report.MeasureAsync(
    "7) WithStatefulReconnect — kesinti sırasında bağlantı reddediliyor",
    Expectation.Exactly(0),
    () => OlcAsync(new Senaryo { Durumlu = true, Kesinti = Kesinti.Reddeder, YeniKimlik = true }),
    note: "İstemci kaldığı yerden devam edemedi ve yeni bir ConnectionId ile döndü; grup üyeliği yeni bağlantıya geçmedi.");

return report.Print();

async Task<int> OlcAsync(Senaryo senaryo)
{
    var kullanici = "k" + Guid.NewGuid().ToString("N")[..8];
    var grup = "oda-" + kullanici;

    await using var vekil = new Vekil(sunucu.Port);
    vekil.Baslat();

    await using var istemci = Istemci.Olustur(vekil.Port, kullanici, grup, senaryo.Durumlu, senaryo.SunucuEkler, senaryo.YenidenKatil);
    await istemci.Baglanti.StartAsync();
    await HubOlaylari.BekleAsync(kullanici, "baglandi");
    if (!senaryo.SunucuEkler)
        await istemci.Baglanti.InvokeAsync("GrubaKatil", grup);
    var ilkKimlik = istemci.Baglanti.ConnectionId;

    if (senaryo.Kesinti is { } kesinti)
    {
        vekil.Kes(kesinti);
        if (senaryo.OlayVar)
            await istemci.YenidenBaglaniyor.Task.WaitAsync(TimeSpan.FromSeconds(15));
        if (!senaryo.Durumlu)
            await HubOlaylari.BekleAsync(kullanici, "koptu");

        vekil.Ac();
        if (senaryo.OlayVar)
        {
            await istemci.YenidenBaglandi.Task.WaitAsync(TimeSpan.FromSeconds(15));
            await HubOlaylari.BekleAsync(kullanici, "baglandi");
        }
        else
        {
            await istemci.IsaretBekleAsync(jeton => sunucu.Hub.Clients.User(kullanici).SendAsync("Isaret", jeton));
        }
    }

    foreach (var no in numaralar)
    {
        if (senaryo.KullaniciyaGonder)
            await sunucu.Hub.Clients.User(kullanici).SendAsync("Mesaj", no);
        else
            await sunucu.Hub.Clients.Group(grup).SendAsync("Mesaj", no);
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
    public bool KullaniciyaGonder { get; init; }
    public bool YenidenKatil { get; init; }
    public bool SunucuEkler { get; init; }
    public bool YeniKimlik { get; init; }
    public bool OlayVar { get; init; } = true;
}
