using Microsoft.EntityFrameworkCore;

namespace Lab_47_RetryOnFailure;

public sealed class Siparis
{
    public int Id { get; set; }
    public Guid IstekAnahtari { get; set; }
    public decimal Tutar { get; set; }
    public List<Kalem> Kalemler { get; } = [];
}

public sealed class Kalem
{
    public int Id { get; set; }
    public int SiparisId { get; set; }
    public string Urun { get; set; } = "";
    public int Adet { get; set; }
}

public sealed class SiparisContext(DbContextOptions<SiparisContext> options) : DbContext(options)
{
    public const string SiparisTablo = "Lab47_DenemeSiparisler";
    public const string KalemTablo = "Lab47_DenemeKalemler";

    public const string OlusturSql = $"""
        IF OBJECT_ID(N'dbo.{KalemTablo}') IS NOT NULL DROP TABLE dbo.{KalemTablo};
        IF OBJECT_ID(N'dbo.{SiparisTablo}') IS NOT NULL DROP TABLE dbo.{SiparisTablo};
        CREATE TABLE dbo.{SiparisTablo} (
            Id            int              IDENTITY(1, 1) NOT NULL CONSTRAINT PK_{SiparisTablo} PRIMARY KEY,
            IstekAnahtari uniqueidentifier NOT NULL,
            Tutar         decimal(18, 2)   NOT NULL
        );
        CREATE TABLE dbo.{KalemTablo} (
            Id        int           IDENTITY(1, 1) NOT NULL CONSTRAINT PK_{KalemTablo} PRIMARY KEY,
            SiparisId int           NOT NULL CONSTRAINT FK_{KalemTablo}_Siparis REFERENCES dbo.{SiparisTablo} (Id),
            Urun      nvarchar(100) NOT NULL,
            Adet      int           NOT NULL
        );
        """;

    public const string KaldirSql = $"""
        IF OBJECT_ID(N'dbo.{KalemTablo}') IS NOT NULL DROP TABLE dbo.{KalemTablo};
        IF OBJECT_ID(N'dbo.{SiparisTablo}') IS NOT NULL DROP TABLE dbo.{SiparisTablo};
        """;

    public DbSet<Siparis> Siparisler => Set<Siparis>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Siparis>(b =>
        {
            b.ToTable(SiparisTablo);
            b.HasKey(x => x.Id);
            b.Property(x => x.Tutar).HasPrecision(18, 2);
            b.HasMany(x => x.Kalemler).WithOne().HasForeignKey(x => x.SiparisId);
        });

        modelBuilder.Entity<Kalem>(b =>
        {
            b.ToTable(KalemTablo);
            b.HasKey(x => x.Id);
            b.Property(x => x.Urun).HasMaxLength(100);
        });
    }
}
