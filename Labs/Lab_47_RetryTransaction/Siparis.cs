using Microsoft.EntityFrameworkCore;

namespace Lab_47_RetryTransaction;

public sealed class Siparis
{
    public int Id { get; set; }
    public Guid IstekAnahtari { get; set; }
    public decimal Tutar { get; set; }
}

public sealed class SiparisContext(DbContextOptions<SiparisContext> options) : DbContext(options)
{
    public const string Tablo = "Lab47_IslemSiparisler";

    public const string OlusturSql = $"""
        IF OBJECT_ID(N'dbo.{Tablo}') IS NOT NULL DROP TABLE dbo.{Tablo};
        CREATE TABLE dbo.{Tablo} (
            Id            int              IDENTITY(1, 1) NOT NULL CONSTRAINT PK_{Tablo} PRIMARY KEY,
            IstekAnahtari uniqueidentifier NOT NULL,
            Tutar         decimal(18, 2)   NOT NULL
        );
        """;

    public const string KaldirSql = $"IF OBJECT_ID(N'dbo.{Tablo}') IS NOT NULL DROP TABLE dbo.{Tablo};";

    public DbSet<Siparis> Siparisler => Set<Siparis>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
        => modelBuilder.Entity<Siparis>(b =>
        {
            b.ToTable(Tablo);
            b.HasKey(x => x.Id);
            b.Property(x => x.Tutar).HasPrecision(18, 2);
        });
}
