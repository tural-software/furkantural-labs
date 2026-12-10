namespace Lab_44_ListPayload;

public sealed record YaziDto
{
    public int Id { get; set; }
    public string Baslik { get; set; } = "";
    public string Slug { get; set; } = "";
    public string Icerik { get; set; } = "";
    public DateTime OlusturmaTarihi { get; set; }
    public DateTime? GuncellemeTarihi { get; set; }
    public int GoruntulenmeSayisi { get; set; }

    public static YaziDto Olustur(int id) => new()
    {
        Id = id,
        Baslik = $"Yazı {id:000} — liste sayfasında projeksiyon",
        Slug = $"yazi-{id:000}-liste-sayfasinda-projeksiyon",
        Icerik = Metin.Icerik(id),
        OlusturmaTarihi = new DateTime(2026, 1, 1).AddDays(id),
        GoruntulenmeSayisi = id * 7,
    };

    public ListeKarti ToListeKarti() => new()
    {
        Id = Id,
        Baslik = Baslik,
        Slug = Slug,
        Ozet = Metin.Ozetle(Icerik),
        Dakika = Metin.Dakika(Metin.KelimeSay(Icerik)),
        Tarih = OlusturmaTarihi,
    };
}

public sealed record ListeKarti
{
    public int Id { get; set; }
    public string Baslik { get; set; } = "";
    public string Slug { get; set; } = "";
    public string Ozet { get; set; } = "";
    public int Dakika { get; set; }
    public DateTime Tarih { get; set; }
}
