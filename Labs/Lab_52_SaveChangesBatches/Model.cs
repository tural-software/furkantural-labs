using Microsoft.EntityFrameworkCore;

namespace Lab_52_SaveChangesBatches;

public sealed class Siparis
{
    public int Id { get; set; }
    public Guid Parti { get; set; }
    public string Musteri { get; set; } = "";
    public int Tutar { get; set; }
    public int Durum { get; set; }
    public List<Kalem> Kalemler { get; set; } = [];
}

public sealed class Kalem
{
    public int Id { get; set; }
    public int SiparisId { get; set; }
    public string Urun { get; set; } = "";
    public int Adet { get; set; }
}

public sealed class GenisSatir
{
    public int Id { get; set; }
    public Guid Parti { get; set; }
    public int A01 { get; set; }
    public int A02 { get; set; }
    public int A03 { get; set; }
    public int A04 { get; set; }
    public int A05 { get; set; }
    public int A06 { get; set; }
    public int A07 { get; set; }
    public int A08 { get; set; }
    public int A09 { get; set; }
    public int A10 { get; set; }
    public int A11 { get; set; }
    public int A12 { get; set; }
    public int A13 { get; set; }
    public int A14 { get; set; }
    public int A15 { get; set; }
    public int A16 { get; set; }
    public int A17 { get; set; }
    public int A18 { get; set; }
    public int A19 { get; set; }
    public int A20 { get; set; }
    public int A21 { get; set; }
    public int A22 { get; set; }
    public int A23 { get; set; }
    public int A24 { get; set; }
    public int A25 { get; set; }
    public int A26 { get; set; }
    public int A27 { get; set; }
    public int A28 { get; set; }
    public int A29 { get; set; }
    public int A30 { get; set; }
}

public sealed class SiparisContext(DbContextOptions<SiparisContext> options) : DbContext(options)
{
    public const string Onek = "Lab52_";
    public const string SiparisTablo = Onek + "Siparisler";
    public const string KalemTablo = Onek + "Kalemler";
    public const string GenisTablo = Onek + "GenisSatirlar";

    public const string KaldirSql = $"""
        IF OBJECT_ID(N'dbo.{KalemTablo}') IS NOT NULL DROP TABLE dbo.{KalemTablo};
        IF OBJECT_ID(N'dbo.{SiparisTablo}') IS NOT NULL DROP TABLE dbo.{SiparisTablo};
        IF OBJECT_ID(N'dbo.{GenisTablo}') IS NOT NULL DROP TABLE dbo.{GenisTablo};
        """;

    public static readonly string OlusturSql = KaldirSql + $"""

        CREATE TABLE dbo.{SiparisTablo} (
            Id      int              IDENTITY(1, 1) NOT NULL CONSTRAINT PK_{SiparisTablo} PRIMARY KEY,
            Parti   uniqueidentifier NOT NULL,
            Musteri nvarchar(100)    NOT NULL,
            Tutar   int              NOT NULL,
            Durum   int              NOT NULL
        );
        CREATE TABLE dbo.{KalemTablo} (
            Id        int           IDENTITY(1, 1) NOT NULL CONSTRAINT PK_{KalemTablo} PRIMARY KEY,
            SiparisId int           NOT NULL CONSTRAINT FK_{KalemTablo}_Siparis REFERENCES dbo.{SiparisTablo} (Id),
            Urun      nvarchar(100) NOT NULL,
            Adet      int           NOT NULL
        );
        CREATE TABLE dbo.{GenisTablo} (
            Id    int              IDENTITY(1, 1) NOT NULL CONSTRAINT PK_{GenisTablo} PRIMARY KEY,
            Parti uniqueidentifier NOT NULL,
        {string.Join(",\n", Enumerable.Range(1, 30).Select(i => $"    A{i:00} int NOT NULL"))}
        );
        """;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Siparis>(b =>
        {
            b.ToTable(SiparisTablo);
            b.Property(x => x.Musteri).HasMaxLength(100);
            b.HasMany(x => x.Kalemler).WithOne().HasForeignKey(x => x.SiparisId);
        });

        modelBuilder.Entity<Kalem>(b =>
        {
            b.ToTable(KalemTablo);
            b.Property(x => x.Urun).HasMaxLength(100);
        });

        modelBuilder.Entity<GenisSatir>().ToTable(GenisTablo);
    }
}
