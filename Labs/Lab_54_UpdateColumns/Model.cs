using Microsoft.EntityFrameworkCore;

namespace Lab_54_UpdateColumns;

public sealed class Yazi
{
    public int Id { get; set; }
    public string Baslik { get; set; } = "";
    public string Icerik { get; set; } = "";
    public string Slug { get; set; } = "";
    public int Sayac { get; set; }
    public DateTime CreatedAt { get; set; }
    public int? CreatedBy { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public int? UpdatedBy { get; set; }
    public bool IsActive { get; set; }
    public bool IsDeleted { get; set; }
    public DateTime? DeletedAt { get; set; }
    public int? DeletedBy { get; set; }
}

public sealed class YaziContext(DbContextOptions<YaziContext> options) : DbContext(options)
{
    public const string Tablo = "Lab54_SutunYazilari";
    public const int SatirSayisi = 11;
    public const string EskiBaslik = "Eski başlık";

    public DbSet<Yazi> Yazilar => Set<Yazi>();

    public const string KaldirSql = $"IF OBJECT_ID(N'dbo.{Tablo}') IS NOT NULL DROP TABLE dbo.{Tablo};";

    public static readonly string OlusturSql = KaldirSql + $"""

        CREATE TABLE dbo.{Tablo} (
            Id        int           NOT NULL CONSTRAINT PK_{Tablo} PRIMARY KEY,
            Baslik    nvarchar(200) NOT NULL,
            Icerik    nvarchar(max) NOT NULL,
            Slug      nvarchar(200) NOT NULL,
            Sayac     int           NOT NULL,
            CreatedAt datetime2     NOT NULL,
            CreatedBy int           NULL,
            UpdatedAt datetime2     NULL,
            UpdatedBy int           NULL,
            IsActive  bit           NOT NULL,
            IsDeleted bit           NOT NULL,
            DeletedAt datetime2     NULL,
            DeletedBy int           NULL
        );
        INSERT INTO dbo.{Tablo} (Id, Baslik, Icerik, Slug, Sayac, CreatedAt, CreatedBy, IsActive, IsDeleted)
        SELECT n, N'{EskiBaslik}', CONCAT(N'İçerik ', n), CONCAT(N'yazi-', n), 100, '2026-01-01', 1, 1, 0
        FROM (SELECT TOP ({SatirSayisi}) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS n FROM sys.all_objects) AS s;
        """;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
        => modelBuilder.Entity<Yazi>(b =>
        {
            b.ToTable(Tablo);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Baslik).HasMaxLength(200);
            b.Property(x => x.Slug).HasMaxLength(200);
        });
}
