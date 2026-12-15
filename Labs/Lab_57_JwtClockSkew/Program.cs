using FurkanTural_Labs_Application.Diagnostics;
using Lab_57_JwtClockSkew;

const int N = Duzenek.TokenSayisi;

var report = new LabReport(
    title: "Lab_57 — JWT ClockSkew: süresi 0,5–9,5 dakika önce dolmuş 10 token'ın kaçı 200 aldı",
    claim: "Her senaryoda aynı süreçte JwtBearer kimlik doğrulaması olan bir Kestrel kuruluyor ve korumalı uç önce şu an " +
           "geçerli bir token'la denetleniyor. Ardından 10 token gönderiliyor. Süresi dolmuş senaryolarında token'ların " +
           "exp'i 0,5, 1,5 … 9,5 dakika önce; henüz geçerli olmayan senaryolarında nbf'si 0,5, 1,5 … 9,5 dakika sonra. " +
           "Ölçülen şey, 200 alan token. Reddedilen her token'da WWW-Authenticate gerekçesi de denetleniyor: süresi " +
           "dolmuşlarda 'The token expired at', henüz geçerli olmayanlarda 'The token is not valid before'.",
    metric: "Kabul edilen");

await report.MeasureAsync(
    "1) Varsayılan ayar — süresi dolmuş",
    Expectation.Exactly(5),
    () => Duzenek.OlcAsync(new Senaryo(Kayma.SuresiDolmus, _ => { })),
    note: "ClockSkew'e dokunulmadı; 5 dakikalık pay süresi 0,5–4,5 dakika önce dolan 5 token'ı geçirdi.");

await report.MeasureAsync(
    "2) ClockSkew = TimeSpan.Zero — süresi dolmuş",
    Expectation.Exactly(0),
    () => Duzenek.OlcAsync(new Senaryo(Kayma.SuresiDolmus, p => p.ClockSkew = TimeSpan.Zero)),
    note: "Pay kalkınca 30 saniye önce dolan token da reddedildi.");

await report.MeasureAsync(
    "3) ClockSkew = 1 dk — süresi dolmuş",
    Expectation.Exactly(1),
    () => Duzenek.OlcAsync(new Senaryo(Kayma.SuresiDolmus, p => p.ClockSkew = TimeSpan.FromMinutes(1))),
    note: "Yalnızca 30 saniye önce dolan token pay içinde kaldı.");

await report.MeasureAsync(
    "4) ValidateLifetime = false — süresi dolmuş",
    Expectation.Exactly(N),
    () => Duzenek.OlcAsync(new Senaryo(Kayma.SuresiDolmus, p => p.ValidateLifetime = false)),
    note: "Süre hiç denetlenmedi; 9,5 dakika önce dolan token da geçti.");

await report.MeasureAsync(
    "5) Varsayılan ayar — nbf ileride",
    Expectation.Exactly(5),
    () => Duzenek.OlcAsync(new Senaryo(Kayma.HenuzGecerliDegil, _ => { })),
    note: "Pay iki yöne işliyor: 0,5–4,5 dakika sonra geçerli olacak 5 token şimdiden geçti.");

await report.MeasureAsync(
    "6) ClockSkew = TimeSpan.Zero — nbf ileride",
    Expectation.Exactly(0),
    () => Duzenek.OlcAsync(new Senaryo(Kayma.HenuzGecerliDegil, p => p.ClockSkew = TimeSpan.Zero)),
    note: "Saati 30 saniye ileri giden bir yayıncının az önce verdiği token da reddedildi.");

await report.MeasureAsync(
    "7) ClockSkew = 1 dk — nbf ileride",
    Expectation.Exactly(1),
    () => Duzenek.OlcAsync(new Senaryo(Kayma.HenuzGecerliDegil, p => p.ClockSkew = TimeSpan.FromMinutes(1))),
    note: "30 saniyelik saat farkı tolere edildi, daha büyüğü edilmedi.");

return report.Print();
