using FurkanTural_Labs_Host;

namespace Lab_62_OverPosting;

public sealed class Duzenek(LabApp uygulama, Defter defter)
{
    public const int Basarili = 204;
    public const int Reddedildi = 400;

    public async Task<int> GecenAsync(
        string senaryo,
        Func<int, HttpRequestMessage> istek,
        int beklenenDurum = Basarili,
        int? yazilanGoruntulenme = null)
    {
        defter.Bosalt();

        foreach (var id in Girdiler.Hedefler)
        {
            using var mesaj = istek(id);
            using var yanit = await uygulama.Client.SendAsync(mesaj);
        }

        var sonuclar = defter.Bosalt();
        if (sonuclar.Count != Girdiler.Hedefler.Length)
            throw new InvalidOperationException(
                $"{senaryo}: {Girdiler.Hedefler.Length} istekten {sonuclar.Count} tanesi gözlendi.");

        var basliginYazilmasi = beklenenDurum == Basarili;
        foreach (var sonuc in sonuclar)
        {
            if (sonuc.Durum != beklenenDurum)
                throw new InvalidOperationException(
                    $"{senaryo}: beklenen durum {beklenenDurum}, gelen {sonuc.Durum}.");

            if (sonuc.BaslikYazildi != basliginYazilmasi)
                throw new InvalidOperationException(
                    $"{senaryo}: başlığın yazılması beklenen {basliginYazilmasi}, gözlenen {sonuc.BaslikYazildi}.");

            if (yazilanGoruntulenme is { } beklenen)
            {
                if (sonuc.OncekiGoruntulenme == beklenen)
                    throw new InvalidOperationException(
                        $"{senaryo}: görüntülenme istekten önce de {beklenen}; denetim ayırt etmiyor.");

                if (sonuc.Goruntulenme != beklenen)
                    throw new InvalidOperationException(
                        $"{senaryo}: satırdaki görüntülenme beklenen {beklenen}, gözlenen {sonuc.Goruntulenme}.");
            }
        }

        return sonuclar.Count(s => s.Gecti);
    }
}
