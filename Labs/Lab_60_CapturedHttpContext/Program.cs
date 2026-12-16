using FurkanTural_Labs_Application.Diagnostics;
using Lab_60_CapturedHttpContext;

const int N = Duzenek.IsSayisi;

var report = new LabReport(
    title: "Lab_60 — Yakalanan HttpContext: istekten sonra çalışan 10 arka plan işinin kaçı doğru kullanıcıyı okudu",
    claim: "Her senaryoda aynı süreçte, yalnızca HTTP/1.1 konuşan bir Kestrel kuruluyor; kimlik bir başlıktan doğrulanıyor. " +
           "İstekler elle yazılmış tek bir TCP bağlantısından gidiyor. İş ucu, isteğin içinde Task.Run ile bir arka plan işi " +
           "başlatıp 202 dönüyor; iş bir kapıda bekliyor, kapı açılınca yakaladığı nesneden kullanıcının adını okuyor. Kapı " +
           "ya istek bitmeden, ya bağlantı kapandıktan sonra, ya da aynı bağlantıdan başka bir kullanıcıyla gelen sonraki " +
           "istek sürerken açılıyor. Her senaryo 10 iş çalıştırıyor, her iş yeni bir bağlantıda. Ölçülen şey, kendisini " +
           "başlatan isteğin kullanıcısını okuyan iş.",
    metric: "Doğru");

await report.MeasureAsync(
    "1) HttpContext — iş, istek bitmeden okudu",
    Expectation.Exactly(N),
    () => Duzenek.OlcAsync(new Senaryo(false, Yakalanan.HttpContext, Pencere.IstekIcinde, Okunan.Dogru)),
    note: "İstek sürerken yakalanan bağlam hâlâ o isteğindi.");

await report.MeasureAsync(
    "2) HttpContext — iş, bağlantı kapandıktan sonra okudu",
    Expectation.Exactly(0),
    () => Duzenek.OlcAsync(new Senaryo(false, Yakalanan.HttpContext, Pencere.BaglantiKapandiktan, Okunan.Istisna)),
    note: "Her iş ObjectDisposedException aldı.");

await report.MeasureAsync(
    "3) HttpContext — iş, aynı bağlantıdaki sonraki istek sırasında okudu",
    Expectation.Exactly(0),
    () => Duzenek.OlcAsync(new Senaryo(false, Yakalanan.HttpContext, Pencere.SonrakiIstekSirasinda, Okunan.SonrakiIsteginKullanicisi)),
    note: "İstisna yok; her iş sonraki isteğin kullanıcısını okudu. Sonraki istek aynı HttpContext nesnesini aldı.");

await report.MeasureAsync(
    "4) Request.Headers — iş, sonraki istek sırasında okudu",
    Expectation.Exactly(0),
    () => Duzenek.OlcAsync(new Senaryo(false, Yakalanan.Basliklar, Pencere.SonrakiIstekSirasinda, Okunan.SonrakiIsteginKullanicisi)),
    note: "Bağlam değil yalnızca başlık koleksiyonu yakalandı; iş yine sonraki isteğin başlığını okudu.");

await report.MeasureAsync(
    "5) Request.Headers — iş, bağlantı kapandıktan sonra okudu",
    Expectation.Exactly(0),
    () => Duzenek.OlcAsync(new Senaryo(false, Yakalanan.Basliklar, Pencere.BaglantiKapandiktan, Okunan.Bos)),
    note: "İstisna yok; bağlantı kapanırken Kestrel koleksiyonu sıfırladı ve her iş boş bir değer okudu.");

await report.MeasureAsync(
    "6) HttpContext.User — iş, sonraki istek sırasında okudu",
    Expectation.Exactly(N),
    () => Duzenek.OlcAsync(new Senaryo(false, Yakalanan.Kullanici, Pencere.SonrakiIstekSirasinda, Okunan.Dogru)),
    note: "ClaimsPrincipal isteğe özgü; sonraki istek kendi nesnesini aldı.");

await report.MeasureAsync(
    "7) Kopyalanan ad — iş, sonraki istek sırasında okudu",
    Expectation.Exactly(N),
    () => Duzenek.OlcAsync(new Senaryo(false, Yakalanan.KopyalananAd, Pencere.SonrakiIstekSirasinda, Okunan.Dogru)),
    note: "İşe istekten hiçbir nesne geçmedi, yalnızca bir string.");

await report.MeasureAsync(
    "8) AddHttpContextAccessor + HttpContext — iş, sonraki istek sırasında okudu",
    Expectation.Exactly(0),
    () => Duzenek.OlcAsync(new Senaryo(true, Yakalanan.HttpContext, Pencere.SonrakiIstekSirasinda, Okunan.Istisna)),
    note: "Her iş ObjectDisposedException aldı; sonraki istek yeni bir HttpContext nesnesi aldı.");

await report.MeasureAsync(
    "9) AddHttpContextAccessor + IHttpContextAccessor — iş, istek bitmeden okudu",
    Expectation.Exactly(N),
    () => Duzenek.OlcAsync(new Senaryo(true, Yakalanan.Erisimci, Pencere.IstekIcinde, Okunan.Dogru)),
    note: "Task.Run isteğin yürütme bağlamını işe taşıdı; erişimci o isteği gösterdi.");

await report.MeasureAsync(
    "10) AddHttpContextAccessor + IHttpContextAccessor — iş, sonraki istek sırasında okudu",
    Expectation.Exactly(0),
    () => Duzenek.OlcAsync(new Senaryo(true, Yakalanan.Erisimci, Pencere.SonrakiIstekSirasinda, Okunan.Bos)),
    note: "Her işte erişimcinin HttpContext'i null döndü.");

await report.MeasureAsync(
    "11) AddHttpContextAccessor + Request.Headers — iş, sonraki istek sırasında okudu",
    Expectation.Exactly(0),
    () => Duzenek.OlcAsync(new Senaryo(true, Yakalanan.Basliklar, Pencere.SonrakiIstekSirasinda, Okunan.SonrakiIsteginKullanicisi)),
    note: "Erişimci kaydı bağlamı yeniledi ama başlık koleksiyonunu değil; iş sonraki isteğin başlığını okudu.");

return report.Print();
