using FurkanTural_Labs_Application.Diagnostics;
using Lab_37_TransientDisposables;
using Microsoft.Extensions.DependencyInjection;

const int Isler = 1000;

var report = new LabReport(
    title: "Lab_37 — Transient IDisposable: işler bitti, kök kap kaç nesneyi hâlâ tutuyor",
    claim: $"Bir singleton {Isler} iş çalıştırıyor ve her iş transient kayıtlı bir Baglanti kullanıyor; Baglanti " +
           "IDisposable. Değişen şey nesnenin nasıl elde edildiği. Ölçülen şey işler bittikten sonra kök kabın " +
           "elinde kalan, yani ancak kök kapanırken Dispose edilen Baglanti sayısı.",
    metric: "Kökte kalan");

await report.MeasureAsync(
    "1) Singleton'a gelen IServiceProvider'dan çöz",
    Expectation.Exactly(Isler),
    () => Olc(
        h => h.AddTransient<Baglanti>(),
        s => s.GetRequiredService<Baglanti>().Gonder(),
        erkenKapatilan: 0),
    note: "Singleton bir isteğin scope'unda ilk kez çözüldü, ama kurucusuna gelen IServiceProvider o scope değil, " +
          "kökün kendisi. Kök, oluşturduğu her IDisposable'ı kapanırken Dispose etmek için listesine ekledi.");

await report.MeasureAsync(
    "2) Çözülen tür IDisposable değil, bağımlılığı öyle",
    Expectation.Exactly(Isler),
    () => Olc(
        h => h.AddTransient<Baglanti>().AddTransient<RaporUretici>(),
        s => s.GetRequiredService<RaporUretici>().Uret(),
        erkenKapatilan: 0),
    note: "RaporUretici listeye girmedi, kurucusuna verilen Baglanti girdi. Kabın baktığı şey sizin istediğiniz " +
          "tür değil, ağacın her düğümünde oluşturduğu nesne.");

await report.MeasureAsync(
    "3) Kayıt fabrikayla",
    Expectation.Exactly(Isler),
    () => Olc(
        h => h.AddTransient(s => new Baglanti(s.GetRequiredService<KaynakSayaci>())),
        s => s.GetRequiredService<Baglanti>().Gonder(),
        erkenKapatilan: 0),
    note: "new'i siz yazdınız ama fabrikayı kap çağırdı. Takibe alınma kararı kaydın yaşam süresine bağlı, " +
          "nesnenin nasıl kurulduğuna değil.");

await report.MeasureAsync(
    "4) Çözülen nesne using ile kapatılıyor",
    Expectation.Exactly(Isler),
    () => Olc(
        h => h.AddTransient<Baglanti>(),
        s =>
        {
            using var baglanti = s.GetRequiredService<Baglanti>();
            baglanti.Gonder();
        },
        erkenKapatilan: Isler),
    note: "Bin nesnenin bini de iş biterken kapandı. Kabın listesinden çıkaran bir yol yok: referanslar kökte " +
          "kaldı ve kök kapanırken her biri ikinci kez Dispose edildi.");

await report.MeasureAsync(
    "5) ActivatorUtilities.CreateInstance<Baglanti>, using ile",
    Expectation.Exactly(0),
    () => Olc(
        _ => { },
        s =>
        {
            using var baglanti = ActivatorUtilities.CreateInstance<Baglanti>(s);
            baglanti.Gonder();
        },
        erkenKapatilan: Isler),
    note: "Nesneyi kap değil ActivatorUtilities kurdu; kap onu hiç görmedi. Sahibi çağıran kod, kapatmak da " +
          "onun işi.");

await report.MeasureAsync(
    "6) ActivatorUtilities.CreateInstance<RaporUretici>",
    Expectation.Exactly(Isler),
    () => Olc(
        h => h.AddTransient<Baglanti>(),
        s => ActivatorUtilities.CreateInstance<RaporUretici>(s).Uret(),
        erkenKapatilan: 0),
    note: "RaporUretici'yi ActivatorUtilities kurdu ama kurucu parametresini verdiği sağlayıcıdan istedi. O " +
          "sağlayıcı kök olduğu için Baglanti yine kökün listesine girdi.");

await report.MeasureAsync(
    "7) Her iş kendi scope'unda, using ile",
    Expectation.Exactly(0),
    () => Olc(
        h => h.AddTransient<Baglanti>().AddTransient<RaporUretici>(),
        s =>
        {
            using var kapsam = s.CreateScope();
            kapsam.ServiceProvider.GetRequiredService<RaporUretici>().Uret();
        },
        erkenKapatilan: Isler),
    note: "Baglanti bu kez scope'un listesine girdi ve scope kapanınca Dispose edildi. Kökün listesi boş kaldı.");

await report.MeasureAsync(
    "8) Scope açılıyor, kapatılmıyor",
    Expectation.Exactly(0),
    () => Olc(
        h => h.AddTransient<Baglanti>().AddTransient<RaporUretici>(),
        s =>
        {
            var kapsam = s.CreateScope();
            kapsam.ServiceProvider.GetRequiredService<RaporUretici>().Uret();
        },
        erkenKapatilan: 0),
    note: "Kök alt scope'ları izlemiyor, bu yüzden 0. Ama bin Baglanti'dan hiçbiri hiç Dispose edilmedi: ne iş " +
          "bitince ne de kök kapanınca.");

return report.Print();

static Task<int> Olc(Action<IServiceCollection> kaydet, Action<IServiceProvider> isi, int erkenKapatilan)
{
    var sayac = new KaynakSayaci();
    var hizmetler = new ServiceCollection();
    hizmetler.AddSingleton(sayac);
    hizmetler.AddSingleton<IsCalistirici>();
    kaydet(hizmetler);

    var kok = hizmetler.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });

    using (var istek = kok.CreateScope())
    {
        istek.ServiceProvider.GetRequiredService<IsCalistirici>().Calistir(Isler, isi);
    }

    if (sayac.Olusturulan != Isler)
        throw new InvalidOperationException(
            $"{sayac.Olusturulan} Baglanti oluşturuldu, {Isler} bekleniyordu; senaryo kurulmadı.");

    var kapatilanOnce = sayac.Kapatilan;
    if (kapatilanOnce != erkenKapatilan)
        throw new InvalidOperationException(
            $"Kök kapanmadan önce {kapatilanOnce} Baglanti kapanmıştı, {erkenKapatilan} bekleniyordu; senaryo kurulmadı.");

    kok.Dispose();

    return Task.FromResult(sayac.Kapatilan - kapatilanOnce);
}
