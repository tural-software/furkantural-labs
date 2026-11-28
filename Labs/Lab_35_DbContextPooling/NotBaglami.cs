using Microsoft.EntityFrameworkCore;

namespace Lab_35_DbContextPooling;

public sealed class Not
{
    public int Id { get; set; }
    public string KiraciId { get; set; } = string.Empty;
    public string Baslik { get; set; } = string.Empty;
}

public abstract class NotBaglami : DbContext
{
    public const string Tablo = "Lab35_Notlar";

    public const string OlusturSql = $"""
        IF OBJECT_ID(N'dbo.{Tablo}') IS NOT NULL DROP TABLE dbo.{Tablo};
        CREATE TABLE dbo.{Tablo} (
            Id       int IDENTITY(1,1) NOT NULL PRIMARY KEY,
            KiraciId nvarchar(10)  NOT NULL,
            Baslik   nvarchar(100) NOT NULL
        );
        """;

    public const string KaldirSql = $"IF OBJECT_ID(N'dbo.{Tablo}') IS NOT NULL DROP TABLE dbo.{Tablo};";

    private static int _kurucu;

    protected NotBaglami(DbContextOptions options) : base(options)
        => Interlocked.Increment(ref _kurucu);

    public static int Kurucu => Volatile.Read(ref _kurucu);

    public static void KurucuSifirla() => Volatile.Write(ref _kurucu, 0);

    public string? KiraciId { get; set; }

    public DbSet<Not> Notlar => Set<Not>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Not>(b =>
        {
            b.ToTable(Tablo);
            b.HasKey(n => n.Id);
            b.Property(n => n.KiraciId).HasMaxLength(10).IsRequired();
            b.Property(n => n.Baslik).HasMaxLength(100).IsRequired();
            b.HasQueryFilter(n => n.KiraciId == KiraciId);
        });
    }
}

public sealed class NotContext(DbContextOptions<NotContext> options) : NotBaglami(options);

public sealed class KurucudaOkuyanContext : NotBaglami
{
    public KurucudaOkuyanContext(DbContextOptions<KurucudaOkuyanContext> options, IstekBaglami baglam)
        : base(options)
        => KiraciId = baglam.Kiraci;
}
