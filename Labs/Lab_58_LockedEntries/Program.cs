using FurkanTural_Labs_Application.Diagnostics;
using Lab_58_LockedEntries;

const int Tekrar = 10;
const string Anahtar = "furkan";

var simdi = new DateTime(2026, 12, 15, 12, 0, 0, DateTimeKind.Utc);
var eski = simdi.AddMinutes(-20);

var report = new LabReport(
    title: "Lab_58 — Kilitli girdi: süpürmeye denk gelen 10 denemenin kaçı sayıldı",
    claim: "Başarısız girişleri sayan bir sayaç, kullanıcı başına bir girdiyi ConcurrentDictionary'de tutuyor; girdi bir kuyruk, " +
           "yazmadan önce girdi kilitleniyor. Süpürme, 15 dakikalık pencerede denemesi kalmayan girdiyi siliyor. Her tekrarda " +
           "yeni bir sayaç kuruluyor; kullanıcının 20 dakika önceki tek denemesi yüzünden girdisi bayat. Ardından yeni bir deneme " +
           "ve bir süpürme, ya da iki deneme, iki iş parçacığında belirli bir sırayla buluşturuluyor. Her senaryo toplam 10 deneme " +
           "kaydediyor: 10 tekrarda birer ya da 5 tekrarda ikişer. Ölçülen şey, sayacın sonunda pencere içinde gördüğü deneme.",
    metric: "Sayılan");

await report.MeasureAsync(
    "1) İlk hâl — süpürme denemeden önce ve sonra, üst üste binmeden",
    Expectation.Exactly(Tekrar),
    () => Olc(Yama.IlkHal, Sira.UstUsteBinmeden),
    note: "Süpürme bayat girdiyi sildi, deneme yeni bir girdiye yazıldı, ikinci süpürme ona dokunmadı.");

await report.MeasureAsync(
    "2) İlk hâl — süpürme, deneme girdiyi aldıktan sonra",
    Expectation.Exactly(0),
    () => Olc(Yama.IlkHal, Sira.SupurmeGirdiAlindiktanSonra),
    note: "Deneme, süpürmenin sözlükten çıkardığı girdiye yazıldı.");

await report.MeasureAsync(
    "3) İlk hâl — deneme, süpürme karar verdikten sonra",
    Expectation.Exactly(0),
    () => Olc(Yama.IlkHal, Sira.DenemeKarardanSonra),
    note: "Deneme yazıldı, süpürme bayat sandığı girdiyi denemeyle birlikte sildi.");

await report.MeasureAsync(
    "4) İlk hâl — giriş ve deneme, süpürme karar verdikten sonra",
    Expectation.Exactly(0),
    () => Olc(Yama.IlkHal, Sira.GirisVeDenemeKarardanSonra),
    note: "Başarılı giriş eski girdiyi sildi, deneme yenisine yazıldı; süpürme anahtarla sildiği için yeniyi götürdü.");

await report.MeasureAsync(
    "5) Yeniden bakma — süpürme, deneme girdiyi aldıktan sonra",
    Expectation.Exactly(Tekrar),
    () => Olc(Yama.YenidenBakma, Sira.SupurmeGirdiAlindiktanSonra),
    note: "Kilidi alan deneme girdinin sözlükte olmadığını gördü ve yeni bir girdiyle yeniden denedi.");

await report.MeasureAsync(
    "6) Yeniden bakma — deneme, süpürme karar verdikten sonra",
    Expectation.Exactly(0),
    () => Olc(Yama.YenidenBakma, Sira.DenemeKarardanSonra),
    note: "Deneme yazarken girdi hâlâ sözlükteydi; silme ondan sonra geldi.");

await report.MeasureAsync(
    "7) Kilit altında silme — deneme, süpürme karar verdikten sonra",
    Expectation.Exactly(0),
    () => Olc(Yama.KilitAltindaSilme, Sira.DenemeKarardanSonra),
    note: "Deneme kilitte bekledi, kilit açıldığında sözlükten çıkmış girdiye yazdı.");

await report.MeasureAsync(
    "8) Kilit altında silme + yeniden bakma — deneme, süpürme karar verdikten sonra",
    Expectation.Exactly(Tekrar),
    () => Olc(Yama.KilitVeYenidenBakma, Sira.DenemeKarardanSonra),
    note: "Kilitte bekleyen deneme, kilidi aldığında girdinin silindiğini gördü ve yeniden denedi.");

await report.MeasureAsync(
    "9) Kilit altında silme + yeniden bakma — giriş ve deneme, süpürme karar verdikten sonra",
    Expectation.Exactly(0),
    () => Olc(Yama.KilitVeYenidenBakma, Sira.GirisVeDenemeKarardanSonra),
    note: "Yeni girdinin kilidi ayrı; süpürme kendi kilidini tutarken anahtarla silip yeni girdiyi götürdü.");

await report.MeasureAsync(
    "10) Üçü birden — süpürme, deneme girdiyi aldıktan sonra",
    Expectation.Exactly(Tekrar),
    () => Olc(Yama.UcuBirden, Sira.SupurmeGirdiAlindiktanSonra));

await report.MeasureAsync(
    "11) Üçü birden — deneme, süpürme karar verdikten sonra",
    Expectation.Exactly(Tekrar),
    () => Olc(Yama.UcuBirden, Sira.DenemeKarardanSonra));

await report.MeasureAsync(
    "12) Üçü birden — giriş ve deneme, süpürme karar verdikten sonra",
    Expectation.Exactly(Tekrar),
    () => Olc(Yama.UcuBirden, Sira.GirisVeDenemeKarardanSonra),
    note: "Süpürme yalnızca karar verdiği girdiyi silebildi; sözlükteki yeni girdi ona eşit değildi.");

await report.MeasureAsync(
    "13) Yeniden bakma + karşılaştırmalı silme — deneme, süpürme karar verdikten sonra",
    Expectation.Exactly(0),
    () => Olc(Yama.YenidenBakmaVeKarsilastirma, Sira.DenemeKarardanSonra),
    note: "Deneme girdiyi değiştirdi ama nesne aynı kaldı; karşılaştırma eşit çıktı ve silme yazılan girdiyi götürdü.");

await report.MeasureAsync(
    "14) İlk hâl — iki deneme üst üste, 5 × 2",
    Expectation.Exactly(Tekrar),
    () => Olc(Yama.IlkHal, Sira.IkiDenemeUstUste),
    note: "İki deneme aynı girdiyi aldı ve aynı kilitte sıraya girdi.");

return report.Print();

Task<int> Olc(Yama yama, Sira sira)
{
    var tekrar = sira == Sira.IkiDenemeUstUste ? Tekrar / 2 : Tekrar;
    var sayilan = 0;

    for (var i = 0; i < tekrar; i++)
    {
        var kesit = new Kesit();
        var sayac = new KilitliSayac(yama, kesit);
        sayac.Kaydet(Anahtar, eski);

        Bulustur(yama, sira, sayac, kesit);

        if (kesit.Bekleyen)
            throw new InvalidOperationException($"{sira}: sıra kurulmadı, ara noktaya gelinmedi.");

        sayilan += sayac.Say(Anahtar, simdi);
    }

    return Task.FromResult(sayilan);
}

void Bulustur(Yama yama, Sira sira, KilitliSayac sayac, Kesit kesit)
{
    switch (sira)
    {
        case Sira.UstUsteBinmeden:
        {
            if (sayac.Supur(simdi) != 1)
                throw new InvalidOperationException("İlk süpürme bayat girdiyi silmedi.");

            sayac.Kaydet(Anahtar, simdi);

            if (sayac.Supur(simdi) != 0)
                throw new InvalidOperationException("İkinci süpürme yeni denemenin girdisini sildi.");

            return;
        }

        case Sira.IkiDenemeUstUste:
        {
            var araya = false;
            kesit.GirdiAlindiginda(() =>
            {
                Task.Run(() => sayac.Kaydet(Anahtar, simdi)).GetAwaiter().GetResult();
                araya = true;
            });

            sayac.Kaydet(Anahtar, simdi);

            if (!araya)
                throw new InvalidOperationException("İkinci deneme araya girmedi.");

            return;
        }

        case Sira.SupurmeGirdiAlindiktanSonra:
        {
            var silinen = -1;
            kesit.GirdiAlindiginda(() => silinen = Task.Run(() => sayac.Supur(simdi)).GetAwaiter().GetResult());
            sayac.Kaydet(Anahtar, simdi);

            if (silinen != 1)
                throw new InvalidOperationException("Araya giren süpürme girdiyi silmedi.");

            return;
        }

        case Sira.DenemeKarardanSonra:
        {
            Yazan? yazan = null;
            YazanDurumu? durum = null;

            kesit.KararVerildiginde(() =>
            {
                yazan = Yazan.Baslat(kesit, () => sayac.Kaydet(Anahtar, simdi));
                durum = yazan.BitenceYaDaKilitteBekleyince();
            });

            sayac.Supur(simdi);
            (yazan ?? throw new InvalidOperationException("Süpürme silmeye karar vermedi.")).Bitir();

            var beklenen = yama.KilitAltindaSil ? YazanDurumu.KilitteBekliyor : YazanDurumu.Bitti;
            if (durum != beklenen)
                throw new InvalidOperationException($"Deneme {beklenen} olmalıydı, {durum} oldu.");

            return;
        }

        case Sira.GirisVeDenemeKarardanSonra:
        {
            Yazan? yazan = null;
            YazanDurumu? durum = null;

            kesit.KararVerildiginde(() =>
            {
                Task.Run(() => sayac.Sifirla(Anahtar)).GetAwaiter().GetResult();
                yazan = Yazan.Baslat(kesit, () => sayac.Kaydet(Anahtar, simdi));
                durum = yazan.BitenceYaDaKilitteBekleyince();
            });

            sayac.Supur(simdi);
            (yazan ?? throw new InvalidOperationException("Süpürme silmeye karar vermedi.")).Bitir();

            if (durum != YazanDurumu.Bitti)
                throw new InvalidOperationException($"Yeni girdiye yazan deneme beklememeliydi, {durum} oldu.");

            return;
        }

        default:
            throw new ArgumentOutOfRangeException(nameof(sira));
    }
}
