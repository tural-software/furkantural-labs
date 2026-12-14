using Microsoft.EntityFrameworkCore;

namespace Lab_55_QueryClockSql;

public interface IUygulamaSaati
{
    DateTime UtcNow { get; }
}

public sealed class SahteSaat(DateTime simdi) : IUygulamaSaati
{
    public DateTime UtcNow { get; } = simdi;
}

public sealed class SabitZaman(DateTimeOffset simdi) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => simdi;
}

public sealed class Olay
{
    public int Id { get; set; }
    public DateTime Baslangic { get; set; }
    public DateTime Bitis { get; set; }
    public DateTimeOffset BitisOfs { get; set; }
    public DateTime Gun { get; set; }
    public DateTime? Guncelleme { get; set; }
}

public sealed class SistemSaatliOlay
{
    public int Id { get; set; }
    public DateTime Bitis { get; set; }
}

public sealed class UygulamaSaatliOlay
{
    public int Id { get; set; }
    public DateTime Bitis { get; set; }
}

public sealed class OlayContext(DbContextOptions<OlayContext> options, IUygulamaSaati saat) : DbContext(options)
{
    public const string Tablo = "Lab55_SqlOlaylari";
    public const string SistemTablo = "Lab55_SqlSistemSuzgecli";
    public const string UygulamaTablo = "Lab55_SqlSaatSuzgecli";

    public IUygulamaSaati Saat { get; } = saat;

    public DbSet<Olay> Olaylar => Set<Olay>();
    public DbSet<SistemSaatliOlay> SistemSaatliOlaylar => Set<SistemSaatliOlay>();
    public DbSet<UygulamaSaatliOlay> UygulamaSaatliOlaylar => Set<UygulamaSaatliOlay>();

    public static readonly string[] Tablolar = [Tablo, SistemTablo, UygulamaTablo];

    public static readonly string KaldirSql = string.Join(Environment.NewLine,
        Tablolar.Select(t => $"IF OBJECT_ID(N'dbo.{t}') IS NOT NULL DROP TABLE dbo.{t};"));

    public static readonly string OlusturSql = KaldirSql + Environment.NewLine + $"""
        CREATE TABLE dbo.{Tablo} (
            Id         int            NOT NULL CONSTRAINT PK_{Tablo} PRIMARY KEY,
            Baslangic  datetime2      NOT NULL,
            Bitis      datetime2      NOT NULL,
            BitisOfs   datetimeoffset NOT NULL,
            Gun        date           NOT NULL,
            Guncelleme datetime2      NULL
        );
        CREATE TABLE dbo.{SistemTablo} (
            Id    int       NOT NULL CONSTRAINT PK_{SistemTablo} PRIMARY KEY,
            Bitis datetime2 NOT NULL
        );
        CREATE TABLE dbo.{UygulamaTablo} (
            Id    int       NOT NULL CONSTRAINT PK_{UygulamaTablo} PRIMARY KEY,
            Bitis datetime2 NOT NULL
        );
        INSERT INTO dbo.{Tablo} (Id, Baslangic, Bitis, BitisOfs, Gun)
        VALUES (1, '2026-01-01', '2026-01-02', '2026-01-02T00:00:00+00:00', '2026-01-01');
        INSERT INTO dbo.{SistemTablo} (Id, Bitis) VALUES (1, '2026-01-02');
        INSERT INTO dbo.{UygulamaTablo} (Id, Bitis) VALUES (1, '2026-01-02');
        """;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Olay>(b =>
        {
            b.ToTable(Tablo);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Gun).HasColumnType("date");
        });

        modelBuilder.Entity<SistemSaatliOlay>(b =>
        {
            b.ToTable(SistemTablo);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.HasQueryFilter(x => x.Bitis > DateTime.UtcNow);
        });

        modelBuilder.Entity<UygulamaSaatliOlay>(b =>
        {
            b.ToTable(UygulamaTablo);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.HasQueryFilter(x => x.Bitis > Saat.UtcNow);
        });
    }
}
