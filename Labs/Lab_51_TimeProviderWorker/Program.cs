using FurkanTural_Labs_Application.Diagnostics;
using Lab_51_TimeProviderWorker;

int[] herOnDakika = [0, 10, 20, 30, 40, 50, 60];

var report = new LabReport(
    title: "Lab_51 — TimeProvider: 10 dakikada bir çalışan işçi, saat 1 saat ileri alındı, kaç tur attı",
    claim: "Her senaryo 10 dakikada bir tur atan bir BackgroundService'in ExecuteAsync'ini çağırıyor; işçi saati " +
           "FakeTimeProvider'dan okuyor. İşçi ilk turunu atıp beklemeye geçince saat 1 saat ileri alınıyor: ya tek adımda " +
           "ya 10'ar dakikalık 6 adımda. Ölçülen şey, işçinin attığı tur; 0. dakikadaki ilk tur dahil doğru cevap 7.",
    metric: "Tur");

await report.MeasureAsync(
    "1) Task.Delay(Aralik) — 6 × Advance(10 dk)",
    Expectation.Exactly(1),
    () => Duzenek.SayAsync(new Senaryo(
        (zaman, kapi) => new GercekGecikmeliIsci(zaman, kapi),
        TekAdim: false,
        BeklenenDakikalar: [0])),
    note: "İşçi saati FakeTimeProvider'dan okuyor ama gerçek saatle bekliyor; saat 1 saat ilerledi, işçi uyanmadı.");

await report.MeasureAsync(
    "2) Task.Delay(Aralik, zaman) — tek Advance(1 saat)",
    Expectation.Exactly(2),
    () => Duzenek.SayAsync(new Senaryo(
        (zaman, kapi) => new GecikmeliIsci(zaman, kapi),
        TekAdim: true,
        BeklenenDakikalar: [0, 60])),
    note: "Bekleme ateşlendi ve işçi bir tur attı; o tur saati 10:00 gördü ve sonraki beklemeyi 10:10'a kurdu. Aradaki 5 tur hiç atılmadı.");

await report.MeasureAsync(
    "3) Task.Delay(Aralik, zaman) — 6 × Advance(10 dk)",
    Expectation.Exactly(7),
    () => Duzenek.SayAsync(new Senaryo(
        (zaman, kapi) => new GecikmeliIsci(zaman, kapi),
        TekAdim: false,
        BeklenenDakikalar: herOnDakika)),
    note: "Her adım bir beklemeyi ateşledi; tur gövdesi eş zamanlı olduğu için işçi her adımın içinde yeni beklemeyi kurdu.");

await report.MeasureAsync(
    "4) PeriodicTimer(Aralik, zaman) — tek Advance(1 saat)",
    Expectation.Exactly(7),
    () => Duzenek.SayAsync(new Senaryo(
        (zaman, kapi) => new PeriyodikIsci(zaman, kapi),
        TekAdim: true,
        BeklenenDakikalar: [0, 60, 60, 60, 60, 60, 60])),
    note: "Periyodik zamanlayıcı tek adımda 6 kez ateşlendi ve işçi 6 tur attı; ama altısı da saati 10:00 olarak gördü.");

await report.MeasureAsync(
    "5) PeriodicTimer(Aralik, zaman) — 6 × Advance(10 dk)",
    Expectation.Exactly(7),
    () => Duzenek.SayAsync(new Senaryo(
        (zaman, kapi) => new PeriyodikIsci(zaman, kapi),
        TekAdim: false,
        BeklenenDakikalar: herOnDakika)),
    note: "Her adım bir kez ateşledi; turlar 09:10, 09:20 … 10:00'da atıldı.");

await report.MeasureAsync(
    "6) Task.Delay(Aralik, zaman) — ilk tur sürerken 6 × Advance(10 dk)",
    Expectation.Exactly(1),
    () => Duzenek.SayAsync(new Senaryo(
        (zaman, kapi) => new GecikmeliIsci(zaman, kapi),
        TekAdim: false,
        BeklenenDakikalar: [0],
        IlkTurSurerken: true)),
    note: "Saat ileri alınırken işçinin kurulu bir beklemesi yoktu; tur bitince bekleme 10:00'dan 10 dakika sonraya kuruldu.");

await report.MeasureAsync(
    "7) PeriodicTimer(Aralik, zaman) — ilk tur sürerken 6 × Advance(10 dk)",
    Expectation.Exactly(2),
    () => Duzenek.SayAsync(new Senaryo(
        (zaman, kapi) => new PeriyodikIsci(zaman, kapi),
        TekAdim: false,
        BeklenenDakikalar: [0, 60],
        IlkTurSurerken: true)),
    note: "Zamanlayıcı 6 kez ateşlendi ama kimse beklemiyordu; PeriodicTimer bunları tek bir bekleyen tike indirdi.");

return report.Print();
