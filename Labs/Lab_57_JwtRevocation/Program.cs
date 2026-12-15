using FurkanTural_Labs_Application.Diagnostics;
using Lab_57_JwtRevocation;

const int N = Duzenek.IstekSayisi;

var report = new LabReport(
    title: "Lab_57 — JWT iptali: çıkıştan sonra giden 10 isteğin kaçı 200 aldı",
    claim: "Her senaryoda aynı süreçte JwtBearer kimlik doğrulaması olan bir ya da iki Kestrel kuruluyor; iki sunucu aynı " +
           "damga deposunu paylaşıyor, önbellekleri ayrı. Token 15 dakikalık ve kullanıcının o anki güvenlik damgasını " +
           "taşıyor. Önce eski token'la her sunucuya bir istek gidiyor ve 200 alması denetleniyor; bu istek önbelleği de " +
           "dolduruyor. Ardından birinci sunucuda çıkış yapılıyor ve depodaki damga yenileniyor. Sonra 10 istek gidiyor: " +
           "ya eski token'la ya da çıkıştan sonra verilen yeni token'la. Ölçülen şey, 200 alan istek. Reddedilen her istekte " +
           "WWW-Authenticate'in invalid_token taşıdığı da denetleniyor.",
    metric: "Kabul edilen");

await report.MeasureAsync(
    "1) Yalnızca imza ve süre — eski token",
    Expectation.Exactly(N),
    () => Duzenek.OlcAsync(new Senaryo(Denetim.Yok, Token.Eski)),
    note: "Çıkış depodaki damgayı değiştirdi ama token'ı okuyan hiçbir şey depoya bakmadı.");

await report.MeasureAsync(
    "2) Damga her istekte depodan — eski token",
    Expectation.Exactly(0),
    () => Duzenek.OlcAsync(new Senaryo(Denetim.Depo, Token.Eski)),
    note: "OnTokenValidated token'daki damgayı depodakiyle karşılaştırdı; imzası ve süresi geçerli token reddedildi.");

await report.MeasureAsync(
    "3) Damga her istekte depodan — yeni girişin token'ı",
    Expectation.Exactly(N),
    () => Duzenek.OlcAsync(new Senaryo(Denetim.Depo, Token.YeniGiris)),
    note: "Denetim yalnızca eski damgayı taşıyanı dışarıda bıraktı.");

await report.MeasureAsync(
    "4) Damga her istekte depodan — eski token, ikinci sunucu",
    Expectation.Exactly(0),
    () => Duzenek.OlcAsync(new Senaryo(Denetim.Depo, Token.Eski, IkinciSunucu: true)),
    note: "Çıkış birinci sunucuda yapıldı; ikinci sunucu da aynı depoyu okuduğu için reddetti.");

await report.MeasureAsync(
    "5) Damga 1 dk önbellekte — eski token",
    Expectation.Exactly(N),
    () => Duzenek.OlcAsync(new Senaryo(Denetim.Onbellek, Token.Eski)),
    note: "Önbellekte çıkıştan önceki damga duruyordu; eski token onunla eşleşti.");

await report.MeasureAsync(
    "6) Damga 1 dk önbellekte — yeni girişin token'ı",
    Expectation.Exactly(0),
    () => Duzenek.OlcAsync(new Senaryo(Denetim.Onbellek, Token.YeniGiris)),
    note: "Aynı eski kayıt yüzünden yeni damgayı taşıyan token reddedildi.");

await report.MeasureAsync(
    "7) Önbellek, çıkışta siliniyor — eski token",
    Expectation.Exactly(0),
    () => Duzenek.OlcAsync(new Senaryo(Denetim.OnbellekCikistaSiliniyor, Token.Eski)),
    note: "Çıkış önbellek kaydını sildi; sonraki istek depodaki yeni damgayı okudu.");

await report.MeasureAsync(
    "8) Önbellek, çıkışta siliniyor — yeni girişin token'ı",
    Expectation.Exactly(N),
    () => Duzenek.OlcAsync(new Senaryo(Denetim.OnbellekCikistaSiliniyor, Token.YeniGiris)),
    note: "Silinen kaydın yerine yeni damga geldi.");

await report.MeasureAsync(
    "9) Önbellek, çıkışta siliniyor — eski token, ikinci sunucu",
    Expectation.Exactly(N),
    () => Duzenek.OlcAsync(new Senaryo(Denetim.OnbellekCikistaSiliniyor, Token.Eski, IkinciSunucu: true)),
    note: "Silme yalnızca çıkışı alan sunucunun önbelleğine ulaştı; ikinci sunucu eski damgayla devam etti.");

await report.MeasureAsync(
    "10) Damga her istekte depodan — yeni girişin token'ı, ikinci sunucu",
    Expectation.Exactly(N),
    () => Duzenek.OlcAsync(new Senaryo(Denetim.Depo, Token.YeniGiris, IkinciSunucu: true)),
    note: "İkinci sunucu da ortak depodaki yeni damgayı okudu.");

await report.MeasureAsync(
    "11) Önbellek, çıkışta siliniyor — yeni girişin token'ı, ikinci sunucu",
    Expectation.Exactly(0),
    () => Duzenek.OlcAsync(new Senaryo(Denetim.OnbellekCikistaSiliniyor, Token.YeniGiris, IkinciSunucu: true)),
    note: "İkinci sunucunun önbelleğinde çıkıştan önceki damga duruyordu; yeni girişin token'ı onunla eşleşmedi.");

return report.Print();
