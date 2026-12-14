using Microsoft.EntityFrameworkCore;

namespace Lab_55_QueryClockRows;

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

public sealed class Kayit
{
    public int Id { get; set; }
    public DateTime BitisZamani { get; set; }
}

public sealed class SistemSaatliKayit
{
    public int Id { get; set; }
    public DateTime BitisZamani { get; set; }
}

public sealed class UygulamaSaatliKayit
{
    public int Id { get; set; }
    public DateTime BitisZamani { get; set; }
}

public sealed class KayitContext(DbContextOptions<KayitContext> options, IUygulamaSaati saat) : DbContext(options)
{
    public const string Tablo = "Lab55_SureliKayitlar";
    public const string SistemTablo = "Lab55_SistemSuzgecliKayitlar";
    public const string UygulamaTablo = "Lab55_SaatSuzgecliKayitlar";
    public const int Dolan = 10;
    public const int Suren = 10;

    public IUygulamaSaati Saat { get; } = saat;

    public DbSet<Kayit> Kayitlar => Set<Kayit>();
    public DbSet<SistemSaatliKayit> SistemSaatliKayitlar => Set<SistemSaatliKayit>();
    public DbSet<UygulamaSaatliKayit> UygulamaSaatliKayitlar => Set<UygulamaSaatliKayit>();

    public static readonly string KaldirSql = string.Join(Environment.NewLine,
        new[] { Tablo, SistemTablo, UygulamaTablo }.Select(t => $"IF OBJECT_ID(N'dbo.{t}') IS NOT NULL DROP TABLE dbo.{t};"));

    public static readonly string OlusturSql = KaldirSql + Environment.NewLine + string.Join(Environment.NewLine,
        new[] { Tablo, SistemTablo, UygulamaTablo }.Select(t => $"""
            CREATE TABLE dbo.{t} (
                Id          int       NOT NULL CONSTRAINT PK_{t} PRIMARY KEY,
                BitisZamani datetime2 NOT NULL
            );
            """));

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Kayit>(b =>
        {
            b.ToTable(Tablo);
            b.Property(x => x.Id).ValueGeneratedNever();
        });

        modelBuilder.Entity<SistemSaatliKayit>(b =>
        {
            b.ToTable(SistemTablo);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.HasQueryFilter(x => x.BitisZamani > DateTime.UtcNow);
        });

        modelBuilder.Entity<UygulamaSaatliKayit>(b =>
        {
            b.ToTable(UygulamaTablo);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.HasQueryFilter(x => x.BitisZamani > Saat.UtcNow);
        });
    }
}
