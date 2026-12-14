using Microsoft.EntityFrameworkCore;

namespace Lab_52_SaveChangesFailure;

public sealed class Kayit
{
    public int Id { get; set; }
    public Guid Parti { get; set; }
    public string Kod { get; set; } = "";
    public int Deger { get; set; }
}

public sealed class KayitContext(DbContextOptions<KayitContext> options) : DbContext(options)
{
    public const string Tablo = "Lab52_Kayitlar";

    public const string KaldirSql = $"IF OBJECT_ID(N'dbo.{Tablo}') IS NOT NULL DROP TABLE dbo.{Tablo};";

    public const string OlusturSql = KaldirSql + $"""

        CREATE TABLE dbo.{Tablo} (
            Id    int              IDENTITY(1, 1) NOT NULL CONSTRAINT PK_{Tablo} PRIMARY KEY,
            Parti uniqueidentifier NOT NULL,
            Kod   nvarchar(50)     NOT NULL,
            Deger int              NOT NULL
        );
        CREATE UNIQUE INDEX UX_{Tablo}_Kod ON dbo.{Tablo} (Kod);
        """;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Kayit>(b =>
        {
            b.ToTable(Tablo);
            b.Property(x => x.Kod).HasMaxLength(50);
        });
    }
}
