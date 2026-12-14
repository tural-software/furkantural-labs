using Microsoft.EntityFrameworkCore;

namespace Lab_53_CollectionParameters;

public sealed class Yazi
{
    public int Id { get; set; }
    public int KategoriId { get; set; }
    public int YazarId { get; set; }
    public string Baslik { get; set; } = "";
}

public sealed class YaziContext(DbContextOptions<YaziContext> options) : DbContext(options)
{
    public const string Tablo = "Lab53_ParametreYazilari";
    public const int SatirSayisi = 3000;

    public DbSet<Yazi> Yazilar => Set<Yazi>();

    public const string KaldirSql = $"IF OBJECT_ID(N'dbo.{Tablo}') IS NOT NULL DROP TABLE dbo.{Tablo};";

    public static readonly string OlusturSql = KaldirSql + $"""

        CREATE TABLE dbo.{Tablo} (
            Id         int           NOT NULL CONSTRAINT PK_{Tablo} PRIMARY KEY,
            KategoriId int           NOT NULL,
            YazarId    int           NOT NULL,
            Baslik     nvarchar(100) NOT NULL
        );
        INSERT INTO dbo.{Tablo} (Id, KategoriId, YazarId, Baslik)
        SELECT TOP ({SatirSayisi}) n, n % 10, n % 100, CONCAT(N'Yazı ', n)
        FROM (SELECT ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS n
              FROM sys.all_objects AS a CROSS JOIN sys.all_objects AS b) AS s
        ORDER BY n;
        """;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
        => modelBuilder.Entity<Yazi>(b =>
        {
            b.ToTable(Tablo);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Baslik).HasMaxLength(100);
        });
}
