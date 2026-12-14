using System.Diagnostics;
using FurkanTural_Labs_Application.Diagnostics;
using Lab_51_TimeProviderWaits;

const int N = Duzenek.BeklemeSayisi;
var sure = Duzenek.Sure;

var report = new LabReport(
    title: "Lab_51 — TimeProvider: saat 1 saat ileri alındı, 10 dakikalık 10 bekleyişin kaçı bitti",
    claim: "Her senaryo 10 bekleyiş kuruyor; her biri 10 dakika sonra bitmeli. Sonra hem projelerdeki IClock'a benzeyen " +
           "sahte saat hem FakeTimeProvider 1 saat ileri alınıyor; gerçek zamanda yalnızca 100 ms geçiyor. Ölçülen şey, " +
           "saatin ileri alınmasıyla biten bekleyiş.",
    metric: "Biten");

await report.MeasureAsync(
    "1) Sahte IClock — UtcNow >= son tarih",
    Expectation.Exactly(N),
    () => Duzenek.SayAsync((saat, _, _) =>
    {
        var sonTarih = saat.UtcNow + sure;
        return new Bekleyis(() => saat.UtcNow >= sonTarih);
    }),
    note: "Saati okuyan kod sahte saatin ileri alındığını gördü; her son tarih geçmiş sayıldı.");

await report.MeasureAsync(
    "2) Sahte IClock — Task.Delay(son tarih - UtcNow)",
    Expectation.Exactly(0),
    () => Duzenek.SayAsync((saat, _, iptal) =>
    {
        var sonTarih = saat.UtcNow + sure;
        var bekleme = Task.Delay(sonTarih - saat.UtcNow, iptal);
        return new Bekleyis(() => bekleme.IsCompleted);
    }),
    note: "Süre sahte saatten hesaplandı ama bekleme gerçek saatle kuruldu; sahte saatin ileri gitmesi onu uyandırmadı.");

await report.MeasureAsync(
    "3) Task.Delay(10 dk, zaman)",
    Expectation.Exactly(N),
    () => Duzenek.SayAsync((_, zaman, iptal) =>
    {
        var bekleme = Task.Delay(sure, zaman, iptal);
        return new Bekleyis(
            () => bekleme.IsCompleted,
            () => Beklenen(bekleme, TaskStatus.RanToCompletion));
    }),
    note: "Zamanlayıcı FakeTimeProvider'dan kuruldu; Advance onu ateşledi ve bekleme başarıyla bitti.");

await report.MeasureAsync(
    "4) SemaphoreSlim.WaitAsync(10 dk)",
    Expectation.Exactly(0),
    () => Duzenek.SayAsync((_, _, iptal) =>
    {
        var kapi = new SemaphoreSlim(0);
        var bekleme = kapi.WaitAsync(sure, iptal);
        return new Bekleyis(() => bekleme.IsCompleted);
    }),
    note: "SemaphoreSlim'in zaman aşımı parametresi TimeProvider almıyor; zaman aşımı gerçek saatle sayılıyor.");

await report.MeasureAsync(
    "5) SemaphoreSlim.WaitAsync + new CancellationTokenSource(10 dk, zaman)",
    Expectation.Exactly(N),
    () => Duzenek.SayAsync((_, zaman, _) =>
    {
        var kapi = new SemaphoreSlim(0);
        var zamanAsimi = new CancellationTokenSource(sure, zaman);
        var bekleme = kapi.WaitAsync(zamanAsimi.Token);
        return new Bekleyis(
            () => bekleme.IsCompleted,
            () => Beklenen(bekleme, TaskStatus.Canceled));
    }),
    note: "Zaman aşımı FakeTimeProvider'a bağlı bir iptal belirteciyle verildi; Advance belirteci iptal etti, bekleme iptalle bitti.");

await report.MeasureAsync(
    "6) Task.WaitAsync(10 dk)",
    Expectation.Exactly(0),
    () => Duzenek.SayAsync((_, _, iptal) =>
    {
        var hicBitmeyen = new TaskCompletionSource().Task;
        var bekleme = hicBitmeyen.WaitAsync(sure, iptal);
        return new Bekleyis(() => bekleme.IsCompleted);
    }),
    note: "Zaman aşımı gerçek saatle sayıldı; sahte saat ileri gitse de dolmadı.");

await report.MeasureAsync(
    "7) Task.WaitAsync(10 dk, zaman)",
    Expectation.Exactly(N),
    () => Duzenek.SayAsync((_, zaman, iptal) =>
    {
        var hicBitmeyen = new TaskCompletionSource().Task;
        var bekleme = hicBitmeyen.WaitAsync(sure, zaman, iptal);
        return new Bekleyis(
            () => bekleme.IsCompleted,
            () =>
            {
                Beklenen(bekleme, TaskStatus.Faulted);
                if (bekleme.Exception!.InnerException is not TimeoutException)
                    throw new InvalidOperationException("WaitAsync TimeoutException dışında bir hatayla bitti.");
            });
    }),
    note: "Aynı çağrının TimeProvider alan aşırı yüklemesi; Advance zaman aşımını doldurdu, bekleme TimeoutException ile bitti.");

await report.MeasureAsync(
    "8) Stopwatch.GetElapsedTime >= 10 dk",
    Expectation.Exactly(0),
    () => Duzenek.SayAsync((_, _, _) =>
    {
        var baslangic = Stopwatch.GetTimestamp();
        return new Bekleyis(() => Stopwatch.GetElapsedTime(baslangic) >= sure);
    }),
    note: "Stopwatch makinenin monoton sayacını okuyor; geçen süre yaklaşık 100 ms.");

await report.MeasureAsync(
    "9) zaman.GetElapsedTime >= 10 dk",
    Expectation.Exactly(N),
    () => Duzenek.SayAsync((_, zaman, _) =>
    {
        var baslangic = zaman.GetTimestamp();
        return new Bekleyis(() => zaman.GetElapsedTime(baslangic) >= sure);
    }),
    note: "Zaman damgası FakeTimeProvider'dan alındı; geçen süre 1 saat göründü.");

await report.MeasureAsync(
    "10) AdjustTime(+1 saat) — Task.Delay(10 dk, zaman)",
    Expectation.Exactly(0),
    () => Duzenek.SayAsync(
        (_, zaman, iptal) =>
        {
            var bekleme = Task.Delay(sure, zaman, iptal);
            return new Bekleyis(() => bekleme.IsCompleted);
        },
        ilerlet: zaman => zaman.AdjustTime(zaman.GetUtcNow() + Duzenek.Ileri)),
    note: "AdjustTime saatin ayarlanmasını taklit ediyor, zamanın geçmesini değil: GetUtcNow 1 saat ileri gitti ama " +
          "bekleyen zamanlayıcıların uyanma anları da aynı miktarda kaydırıldı.");

return report.Print();

static void Beklenen(Task bekleme, TaskStatus durum)
{
    if (bekleme.IsCompleted && bekleme.Status != durum)
        throw new InvalidOperationException($"Bekleme {durum} yerine {bekleme.Status} ile bitti.");
}
