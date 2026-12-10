using Microsoft.EntityFrameworkCore;

namespace Lab_44_ProjectionBytes;

public sealed class Yazi
{
    public int Id { get; set; }
    public string Baslik { get; set; } = "";
    public string Slug { get; set; } = "";
    public string Icerik { get; set; } = "";
    public string Ozet { get; set; } = "";
    public int KelimeSayisi { get; set; }
    public DateTime OlusturmaTarihi { get; set; }
    public int GoruntulenmeSayisi { get; set; }

    public static Yazi Olustur(int id)
    {
        var icerik = Metin.Icerik(id);
        return new Yazi
        {
            Id = id,
            Baslik = $"Yazı {id:000} — liste sayfasında projeksiyon",
            Slug = $"yazi-{id:000}-liste-sayfasinda-projeksiyon",
            Icerik = icerik,
            Ozet = Metin.Ozetle(icerik),
            KelimeSayisi = Metin.KelimeSay(icerik),
            OlusturmaTarihi = new DateTime(2026, 1, 1).AddDays(id),
            GoruntulenmeSayisi = id * 7,
        };
    }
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

public sealed class KartSatiri
{
    public int Id { get; set; }
    public string Baslik { get; set; } = "";
    public string Slug { get; set; } = "";
    public string Ozet { get; set; } = "";
    public int KelimeSayisi { get; set; }
    public DateTime OlusturmaTarihi { get; set; }

    public ListeKarti ToListeKarti() => new()
    {
        Id = Id,
        Baslik = Baslik,
        Slug = Slug,
        Ozet = Ozet,
        Dakika = Metin.Dakika(KelimeSayisi),
        Tarih = OlusturmaTarihi,
    };
}

public static class YaziEslemesi
{
    public static ListeKarti ToListeKarti(this Yazi yazi) => new()
    {
        Id = yazi.Id,
        Baslik = yazi.Baslik,
        Slug = yazi.Slug,
        Ozet = Metin.Ozetle(yazi.Icerik),
        Dakika = Metin.Dakika(Metin.KelimeSay(yazi.Icerik)),
        Tarih = yazi.OlusturmaTarihi,
    };
}

public sealed class YaziContext(DbContextOptions<YaziContext> options) : DbContext(options)
{
    public const string Tablo = "Lab44_Yazilar";

    public const string OlusturSql = $"""
        IF OBJECT_ID(N'dbo.{Tablo}') IS NOT NULL DROP TABLE dbo.{Tablo};
        CREATE TABLE dbo.{Tablo} (
            Id                 int           NOT NULL PRIMARY KEY,
            Baslik             nvarchar(200) NOT NULL,
            Slug               nvarchar(200) NOT NULL,
            Icerik             nvarchar(max) NOT NULL,
            Ozet               nvarchar(200) NOT NULL,
            KelimeSayisi       int           NOT NULL,
            OlusturmaTarihi    datetime2     NOT NULL,
            GoruntulenmeSayisi int           NOT NULL
        );
        """;

    public const string KaldirSql = $"IF OBJECT_ID(N'dbo.{Tablo}') IS NOT NULL DROP TABLE dbo.{Tablo};";

    public const string TumSutunlarSql = $"SELECT TOP (@Boyut) * FROM dbo.{Tablo} ORDER BY Id DESC";

    public const string KartSutunlariSql =
        $"SELECT TOP (@Boyut) Id, Baslik, Slug, Ozet, KelimeSayisi, OlusturmaTarihi FROM dbo.{Tablo} ORDER BY Id DESC";

    public DbSet<Yazi> Yazilar => Set<Yazi>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
        => modelBuilder.Entity<Yazi>(b =>
        {
            b.ToTable(Tablo);
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Baslik).HasMaxLength(200);
            b.Property(x => x.Slug).HasMaxLength(200);
            b.Property(x => x.Ozet).HasMaxLength(200);
        });
}
