using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Lab_59_GuidKeyPages;

public sealed class Satir
{
    public Guid Id { get; set; }
    public int Sira { get; set; }
    public string Icerik { get; set; } = "";
}

public enum Kaynak
{
    EfCore,
    Sunucu,
    NewGuid,
    Version7,
    Version7ArtanAn
}

public static class Tablo
{
    public const string Ad = "Lab59_GuidAnahtarlar";
    public const string BirincilAnahtar = "PK_Lab59_GuidAnahtarlar";
    public const int IcerikUzunlugu = 180;

    public const int SatirBasligiBayti = 4;
    public const int AnahtarBayti = 16;
    public const int SiraBayti = 4;
    public const int IcerikBayti = IcerikUzunlugu * 2;
    public const int SutunSayisiBayti = 2;
    public const int BosBitEslemiBayti = 1;
    public const int SatirBayti = SatirBasligiBayti + AnahtarBayti + SiraBayti + IcerikBayti + SutunSayisiBayti + BosBitEslemiBayti;
    public const int YuvaBayti = 2;
    public const int SayfaVeriAlani = 8096;
    public const int SayfaBasinaSatir = SayfaVeriAlani / (SatirBayti + YuvaBayti);

    public static readonly string OlusturSql = $"""
        IF OBJECT_ID(N'dbo.{Ad}') IS NOT NULL DROP TABLE dbo.{Ad};
        CREATE TABLE dbo.{Ad} (
            Id     uniqueidentifier NOT NULL CONSTRAINT DF_{Ad}_Id DEFAULT NEWSEQUENTIALID()
                                    CONSTRAINT {BirincilAnahtar} PRIMARY KEY CLUSTERED,
            Sira   int              NOT NULL,
            Icerik nchar({IcerikUzunlugu}) NOT NULL
        );
        """;

    public const string KaldirSql = $"IF OBJECT_ID(N'dbo.{Ad}') IS NOT NULL DROP TABLE dbo.{Ad};";

    public const string YaprakSayfaSql = $"""
        SELECT CAST(SUM(s.page_count) AS int) AS Value
        FROM sys.dm_db_index_physical_stats(DB_ID(), OBJECT_ID(N'dbo.{Ad}'), 1, NULL, 'DETAILED') AS s
        WHERE s.index_level = 0 AND s.alloc_unit_type_desc = 'IN_ROW_DATA'
        """;
}

public abstract class SatirContext(DbContextOptions options) : DbContext(options)
{
    public DbSet<Satir> Satirlar => Set<Satir>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
        => modelBuilder.Entity<Satir>(b =>
        {
            b.ToTable(Tablo.Ad);
            b.HasKey(x => x.Id).HasName(Tablo.BirincilAnahtar);
            b.Property(x => x.Icerik).HasMaxLength(Tablo.IcerikUzunlugu).IsFixedLength();
            AnahtariKur(b);
        });

    protected virtual void AnahtariKur(EntityTypeBuilder<Satir> b)
    {
    }
}

public sealed class IstemciContext(DbContextOptions<IstemciContext> options) : SatirContext(options);

public sealed class SunucuContext(DbContextOptions<SunucuContext> options) : SatirContext(options)
{
    protected override void AnahtariKur(EntityTypeBuilder<Satir> b)
        => b.Property(x => x.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
}
