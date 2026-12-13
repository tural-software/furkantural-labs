using System.Diagnostics;
using FurkanTural_Labs_Application.Diagnostics;
using Lab_40_LogVolume;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.Buffering;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Trace;

const int KayitBasinaAyrinti = 3;
const int BozukKayit = 7;
const int IsSayisi = 10;
const int OrneklenenIs = 3;

var ayrinti = KayitBasinaAyrinti * MutabakatIscisi.KayitSayisi;
var hatayaKadarAyrinti = KayitBasinaAyrinti * BozukKayit;
var saglikliIsinHepsi = ayrinti + 1;
var hataliIsinHepsi = ayrinti + 2;

var report = new LabReport(
    title: "Lab_40 — Log hacmi: bir worker servisinden kaç kayıt çıkıyor",
    claim: $"Bir mutabakat işçisi her işte {MutabakatIscisi.KayitSayisi} kaydı işliyor; her kayıt için {KayitBasinaAyrinti} " +
           $"Debug, iş sonunda 1 Information yazıyor. Hatalı işte {BozukKayit}. kayıt bir Error daha yazıyor. Değişen " +
           "şey en düşük seviye, tampon ve örnekleme. Ölçülen, OpenTelemetry dışa aktarıcısına ulaşan kayıt sayısı.",
    metric: "Kayıt");

await report.MeasureAsync(
    "1) Information, sağlıklı iş",
    Expectation.Exactly(1),
    () => CalistirAsync(Seviye(LogLevel.Information), Is(1, hatali: false)),
    note: "Yalnızca iş sonu kaydı çıktı.");

await report.MeasureAsync(
    "2) Information, hatalı iş",
    Expectation.Exactly(2),
    () => CalistirAsync(Seviye(LogLevel.Information), Is(1, hatali: true)),
    note: $"Error göründü, ama hatadan önceki {hatayaKadarAyrinti} Debug kaydı hiç yazılmadı: hatanın öncesi yok.");

await report.MeasureAsync(
    "3) Debug, sağlıklı iş",
    Expectation.Exactly(saglikliIsinHepsi),
    () => CalistirAsync(Seviye(LogLevel.Debug), Is(1, hatali: false)),
    note: "Ayrıntı var, ama hiçbir şey ters gitmemişken de her işte süreçten çıkıyor.");

await report.MeasureAsync(
    "4) Debug + global tampon, sağlıklı iş",
    Expectation.Exactly(1),
    () => CalistirAsync(Tamponlu(), Is(1, hatali: false)),
    note: $"{ayrinti} Debug kaydı bellekteki tampona girdi ve hiç dökülmedi. Dışarı yalnızca iş sonu kaydı çıktı.");

await report.MeasureAsync(
    "5) Debug + global tampon, hatalı iş",
    Expectation.Exactly(hataliIsinHepsi),
    () => CalistirAsync(Tamponlu(), Is(1, hatali: true)),
    note: $"Error anında Flush() tampondaki {hatayaKadarAyrinti} kaydı döktü. Kalan {ayrinti - hatayaKadarAyrinti} Debug " +
          "kaydı tampona hiç girmedi: döküm tamponu varsayılan olarak 30 saniye kapatıyor (AutoFlushDuration).");

await report.MeasureAsync(
    "6) Aynısı, AutoFlushDuration = 0",
    Expectation.Exactly(hatayaKadarAyrinti + 2),
    () => CalistirAsync(Tamponlu(TimeSpan.Zero), Is(1, hatali: true)),
    note: $"Döküm sonrası pencere kapalı. Yalnızca hatadan önceki {hatayaKadarAyrinti} kayıt döküldü; hatadan sonraki " +
          $"{ayrinti - hatayaKadarAyrinti} kayıt tamponda kaldı.");

await report.MeasureAsync(
    "7) Global tampon, önce sağlıklı sonra hatalı iş",
    Expectation.Exactly(saglikliIsinHepsi + hataliIsinHepsi),
    () => CalistirAsync(Tamponlu(), Is(1, hatali: false), Is(2, hatali: true)),
    note: $"Tampon işe değil sürece ait. 2. işin hatası 1. işin {ayrinti} Debug kaydını da döktü; sağlıklı iş de Debug " +
          $"seviyesindeki kadar, {saglikliIsinHepsi} kayıt bıraktı.");

await report.MeasureAsync(
    "8) Global tampon, önce hatalı sonra sağlıklı iş",
    Expectation.Exactly(hataliIsinHepsi + saglikliIsinHepsi),
    () => CalistirAsync(Tamponlu(), Is(1, hatali: true), Is(2, hatali: false)),
    note: "Sağlıklı iş, döküm sonrası 30 saniyelik pencereye düştü; Debug kayıtlarının hepsi doğrudan çıktı.");

await report.MeasureAsync(
    $"9) İz tabanlı örnekleme, {IsSayisi} hatalı iş, {OrneklenenIs}'ü örneklendi",
    Expectation.Exactly(OrneklenenIs * 2),
    () => CalistirAsync(Ornekleyici(g => g.AddTraceBasedSampler()), OrneklenenIsler()),
    note: $"AddTraceBasedSampler kaydı yalnızca Activity örneklendiyse geçiriyor; seviyeye bakmıyor. Örneklenmeyen " +
          $"{IsSayisi - OrneklenenIs} işin Error kaydı da düştü.");

await report.MeasureAsync(
    "10) Aynısı, hatayı koruyan özel örnekleyici",
    Expectation.Exactly(OrneklenenIs * 2 + (IsSayisi - OrneklenenIs)),
    () => CalistirAsync(Ornekleyici(g => g.AddSampler<HatayiKoruyanOrnekleyici>()), OrneklenenIsler()),
    note: "Error ve üstü her zaman geçiyor, gerisi izin kararına uyuyor. Örneklenmeyen her işten yalnızca Error kaydı çıktı.");

return report.Print();

async Task<int> CalistirAsync(Action<ILoggingBuilder> gunluk, params MutabakatIsi[] isler)
{
    var aktarici = new SayanAktarici(MutabakatKayitlari.Kategori);
    var kuyruk = new IsKuyrugu(isler);

    var builder = Host.CreateApplicationBuilder();
    builder.Logging.ClearProviders();
    builder.Logging.AddOpenTelemetry(o => o.AddProcessor(new SimpleLogRecordExportProcessor(aktarici)));
    builder.Logging.AddFilter("Microsoft", LogLevel.Warning);
    gunluk(builder.Logging);

    builder.Services.AddOpenTelemetry().WithTracing(t => t.AddSource(MutabakatIscisi.Kaynak.Name));
    builder.Services.AddSingleton(kuyruk);
    builder.Services.AddHostedService<MutabakatIscisi>();

    using var host = builder.Build();
    await host.StartAsync();
    await kuyruk.Bitti.Task.WaitAsync(TimeSpan.FromSeconds(30));
    await host.StopAsync();

    var kararlar = kuyruk.Kararlar.ToArray();
    if (kararlar.Length != isler.Length)
        throw new InvalidOperationException(
            $"{isler.Length} işin {kararlar.Length}'{TurkishSuffix.Possessive(kararlar.Length)} işlendi; " +
            "senaryo kurulmadı.");

    for (var i = 0; i < isler.Length; i++)
    {
        var istenen = isler[i].IzBaglami;
        if (istenen != default && kararlar[i] != istenen.TraceFlags.HasFlag(ActivityTraceFlags.Recorded))
            throw new InvalidOperationException(
                $"{isler[i].No}. işin Activity kararı {kararlar[i]?.ToString() ?? "yok"}, iz bayrağı {istenen.TraceFlags}; senaryo kurulmadı.");
    }

    return aktarici.Sayi;
}

static Action<ILoggingBuilder> Seviye(LogLevel seviye) => g => g.SetMinimumLevel(seviye);

static Action<ILoggingBuilder> Tamponlu(TimeSpan? dokumSonrasi = null) => g =>
{
    g.SetMinimumLevel(LogLevel.Debug);
    g.AddGlobalBuffer(o =>
    {
        o.Rules.Add(new LogBufferingFilterRule(logLevel: LogLevel.Debug));
        if (dokumSonrasi is { } sure)
            o.AutoFlushDuration = sure;
    });
};

static Action<ILoggingBuilder> Ornekleyici(Action<ILoggingBuilder> ekle) => g =>
{
    g.SetMinimumLevel(LogLevel.Information);
    ekle(g);
};

MutabakatIsi[] OrneklenenIsler() =>
    [.. Enumerable.Range(1, IsSayisi).Select(no => Is(no, hatali: true, orneklendi: no <= OrneklenenIs))];

static MutabakatIsi Is(int no, bool hatali, bool? orneklendi = null)
{
    var baglam = orneklendi is { } karar
        ? new ActivityContext(
            ActivityTraceId.CreateFromString($"{no:x32}"),
            ActivitySpanId.CreateFromString("b7ad6b7169203331"),
            karar ? ActivityTraceFlags.Recorded : ActivityTraceFlags.None,
            isRemote: true)
        : default;

    return new MutabakatIsi(no, hatali ? BozukKayit : null, baglam);
}
