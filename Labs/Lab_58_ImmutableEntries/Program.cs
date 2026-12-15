using FurkanTural_Labs_Application.Diagnostics;
using Lab_58_ImmutableEntries;

const int Deneme = 10;
const string Anahtar = "furkan";

var simdi = new DateTime(2026, 12, 15, 12, 0, 0, DateTimeKind.Utc);
var eski = simdi.AddMinutes(-20);

var report = new LabReport(
    title: "Lab_58 — Değişmez girdi: üst üste binen 10 denemenin kaçı sayıldı",
    claim: "Aynı sayaç bu kez kilit kullanmıyor: girdi değişmez bir dizi, her deneme yeni bir dizi yazıyor. Süpürme 15 dakikalık " +
           "pencerede denemesi kalmayan girdiyi siliyor. Her tekrarda yeni bir sayaç kuruluyor; kullanıcının 20 dakika önceki " +
           "tek denemesi yüzünden girdisi bayat. Ardından ya iki deneme ya da bir deneme ve bir süpürme, iki iş parçacığında " +
           "belirli bir sırayla buluşturuluyor. Her senaryo toplam 10 deneme kaydediyor: 10 tekrarda birer ya da 5 tekrarda " +
           "ikişer. Ölçülen şey, sayacın sonunda pencere içinde gördüğü deneme.",
    metric: "Sayılan");

await report.MeasureAsync(
    "1) AddOrUpdate, karşılaştırmalı silme — süpürme denemeden önce ve sonra, üst üste binmeden",
    Expectation.Exactly(Deneme),
    () => Olc(Yazim.AddOrUpdate, Silme.Karsilastirarak, Sira.UstUsteBinmeden),
    note: "Süpürme bayat girdiyi sildi, deneme yeni bir girdi yazdı, ikinci süpürme ona dokunmadı.");

await report.MeasureAsync(
    "2) TryGetValue + indeksleyici — iki deneme üst üste, 5 × 2",
    Expectation.Exactly(Deneme / 2),
    () => Olc(Yazim.OkuYaz, Silme.Karsilastirarak, Sira.IkiDenemeUstUste),
    note: "İki deneme aynı diziyi okudu; sonra yazan, öncekinin yazdığını kendi dizisiyle ezdi.");

await report.MeasureAsync(
    "3) AddOrUpdate — iki deneme üst üste, 5 × 2",
    Expectation.Exactly(Deneme),
    () => Olc(Yazim.AddOrUpdate, Silme.Karsilastirarak, Sira.IkiDenemeUstUste),
    note: "Sonra yazanın karşılaştırması tutmadı; AddOrUpdate güncel diziyi okuyup yeniden denedi.");

await report.MeasureAsync(
    "4) AddOrUpdate, koşulsuz silme — deneme, süpürme karar verdikten sonra",
    Expectation.Exactly(0),
    () => Olc(Yazim.AddOrUpdate, Silme.Kosulsuz, Sira.DenemeKarardanSonra),
    note: "Deneme yeni diziyi yazdı; süpürme anahtarla sildiği için bayat sandığı dizinin yerine geleni götürdü.");

await report.MeasureAsync(
    "5) AddOrUpdate, karşılaştırmalı silme — süpürme, deneme girdiyi okuduktan sonra",
    Expectation.Exactly(Deneme),
    () => Olc(Yazim.AddOrUpdate, Silme.Karsilastirarak, Sira.SupurmeGirdiAlindiktanSonra),
    note: "Güncelleme, silinen anahtarı bulamadı; AddOrUpdate ekleme yoluna geçti.");

await report.MeasureAsync(
    "6) AddOrUpdate, karşılaştırmalı silme — deneme, süpürme karar verdikten sonra",
    Expectation.Exactly(Deneme),
    () => Olc(Yazim.AddOrUpdate, Silme.Karsilastirarak, Sira.DenemeKarardanSonra),
    note: "Sözlükteki dizi artık süpürmenin baktığı dizi değildi; silme tutmadı.");

await report.MeasureAsync(
    "7) AddOrUpdate, karşılaştırmalı silme — giriş ve deneme, süpürme karar verdikten sonra",
    Expectation.Exactly(Deneme),
    () => Olc(Yazim.AddOrUpdate, Silme.Karsilastirarak, Sira.GirisVeDenemeKarardanSonra));

return report.Print();

Task<int> Olc(Yazim yazim, Silme silme, Sira sira)
{
    var tekrar = sira == Sira.IkiDenemeUstUste ? Deneme / 2 : Deneme;
    var sayilan = 0;

    for (var i = 0; i < tekrar; i++)
    {
        var kesit = new Kesit();
        var sayac = new DegismezSayac(yazim, silme, kesit);
        sayac.Kaydet(Anahtar, eski);

        Bulustur(yazim, sira, sayac, kesit);

        if (kesit.Bekleyen)
            throw new InvalidOperationException($"{sira}: sıra kurulmadı, ara noktaya gelinmedi.");

        sayilan += sayac.Say(Anahtar, simdi);
    }

    return Task.FromResult(sayilan);
}

void Bulustur(Yazim yazim, Sira sira, DegismezSayac sayac, Kesit kesit)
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

            var beklenenCagri = yazim == Yazim.AddOrUpdate ? 3 : 0;
            if (sayac.GuncellemeCagrisi != beklenenCagri)
                throw new InvalidOperationException(
                    $"Güncelleme fabrikası {beklenenCagri} kez çağrılmalıydı, {sayac.GuncellemeCagrisi} kez çağrıldı.");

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
        case Sira.GirisVeDenemeKarardanSonra:
        {
            Yazan? yazan = null;
            YazanDurumu? durum = null;

            kesit.KararVerildiginde(() =>
            {
                if (sira == Sira.GirisVeDenemeKarardanSonra)
                    Task.Run(() => sayac.Sifirla(Anahtar)).GetAwaiter().GetResult();

                yazan = Yazan.Baslat(kesit, () => sayac.Kaydet(Anahtar, simdi));
                durum = yazan.BitenceYaDaKilitteBekleyince();
            });

            sayac.Supur(simdi);
            (yazan ?? throw new InvalidOperationException("Süpürme silmeye karar vermedi.")).Bitir();

            if (durum != YazanDurumu.Bitti)
                throw new InvalidOperationException($"Kilitsiz sayaçta deneme beklememeliydi, {durum} oldu.");

            return;
        }

        default:
            throw new ArgumentOutOfRangeException(nameof(sira));
    }
}
