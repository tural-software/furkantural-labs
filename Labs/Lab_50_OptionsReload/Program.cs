using FurkanTural_Labs_Application.Diagnostics;
using Lab_50_OptionsReload;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

const int N = Duzenek.IstekSayisi;

var report = new LabReport(
    title: "Lab_50 — Seçenek doğrulaması: başladıktan sonra yüklenen hatalı değer 10 isteğin kaçına ulaştı",
    claim: "Her senaryoda aynı süreçte bir minimal host geçerli ayarlarla başlıyor. Sonra ayar kaynağı TabanAdres'i boş " +
           "dizeyle değiştirip yeniden yükleme bildiriyor ve 10 istek gönderiliyor. Ölçülen şey, hatalı değerin ulaştığı " +
           "istek: yanıtı 500 olan ya da boş adres döndüren.",
    metric: "İstek");

await report.MeasureAsync(
    "1) IOptions<T> — değer yüklemeden önce okunmuş",
    Expectation.Exactly(0),
    () => Duzenek.OlcAsync(new Senaryo(
        Dogrulamali,
        sp => sp.GetRequiredService<IOptions<ApiAyarlari>>().Value.TabanAdres,
        YuklemeHatasi: true)),
    note: "İlk okunan değer önbellekte kaldı; yeniden yükleme ona hiç ulaşmadı. Yükleme çağrısı yine de hata fırlattı.");

await report.MeasureAsync(
    "2) IOptions<T> — değer ilk kez yüklemeden sonra okunuyor",
    Expectation.Exactly(N),
    () => Duzenek.OlcAsync(new Senaryo(
        Dogrulamali,
        sp => sp.GetRequiredService<IOptions<ApiAyarlari>>().Value.TabanAdres,
        YuklemeHatasi: true,
        SunucuHatasi: true,
        OnceOku: false)),
    note: "ValidateOnStart değeri başlangıçta doğruladı ama IOptions<T>'ye yazmadı; ilk okuma hatalı ayarla yapıldı ve her istek 500 aldı.");

await report.MeasureAsync(
    "3) IOptionsSnapshot<T>",
    Expectation.Exactly(N),
    () => Duzenek.OlcAsync(new Senaryo(
        Dogrulamali,
        sp => sp.GetRequiredService<IOptionsSnapshot<ApiAyarlari>>().Value.TabanAdres,
        YuklemeHatasi: true,
        SunucuHatasi: true)),
    note: "Her istek değeri yeniden kurdu, doğrulama her seferinde düştü ve her istek 500 aldı.");

await report.MeasureAsync(
    "4) IOptionsMonitor<T>.CurrentValue",
    Expectation.Exactly(N),
    () => Duzenek.OlcAsync(new Senaryo(
        Dogrulamali,
        sp => sp.GetRequiredService<IOptionsMonitor<ApiAyarlari>>().CurrentValue.TabanAdres,
        YuklemeHatasi: true,
        SunucuHatasi: true)),
    note: "Eski değer önbellekten silindi, yenisi doğrulamadan geçmedi ve her istek 500 aldı.");

await report.MeasureAsync(
    "5) IOptionsMonitor<T>.CurrentValue — doğrulama yok",
    Expectation.Exactly(N),
    () => Duzenek.OlcAsync(new Senaryo(
        b => b.Services.Configure<ApiAyarlari>(b.Configuration.GetSection("Api")),
        sp => sp.GetRequiredService<IOptionsMonitor<ApiAyarlari>>().CurrentValue.TabanAdres,
        YuklemeHatasi: false,
        GorulenDeger: "")),
    note: "Yükleme sessizce geçti; her istek 200 ile boş adresi döndürdü.");

await report.MeasureAsync(
    "6) IOptionsMonitor<T>.OnChange — son geçerli değeri tut",
    Expectation.Exactly(0),
    () => Duzenek.OlcAsync(new Senaryo(
        b =>
        {
            Dogrulamali(b);
            b.Services.AddSingleton<SonGecerliAyar>();
        },
        sp => sp.GetRequiredService<SonGecerliAyar>().Deger.TabanAdres,
        YuklemeHatasi: true,
        Hazirla: sp => sp.GetRequiredService<SonGecerliAyar>())),
    note: "OnChange yalnızca doğrulamadan geçen değerle çağrılıyor; hatalı yüklemede çağrılmadı ve eski adres kaldı.");

return report.Print();

static void Dogrulamali(WebApplicationBuilder builder)
    => builder.Services.AddOptions<ApiAyarlari>().BindConfiguration("Api").ValidateDataAnnotations().ValidateOnStart();
