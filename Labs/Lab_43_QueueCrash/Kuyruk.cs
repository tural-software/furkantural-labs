using Microsoft.EntityFrameworkCore;

namespace Lab_43_QueueCrash;

public sealed class Is
{
    public int Id { get; set; }
    public byte Durum { get; set; }
    public DateTime? KiraBitis { get; set; }
}

public static class Durumlar
{
    public const byte Bekliyor = 0;
    public const byte Isleniyor = 1;
    public const byte Bitti = 2;
}

public sealed class KuyrukContext(DbContextOptions<KuyrukContext> options) : DbContext(options)
{
    public const string Tablo = "Lab43_Cokme";

    public const string OlusturSql = $"""
        IF OBJECT_ID(N'dbo.{Tablo}') IS NOT NULL DROP TABLE dbo.{Tablo};
        CREATE TABLE dbo.{Tablo} (
            Id        int       IDENTITY(1,1) NOT NULL PRIMARY KEY,
            Durum     tinyint   NOT NULL,
            KiraBitis datetime2 NULL
        );
        CREATE INDEX IX_{Tablo}_Durum_Id ON dbo.{Tablo} (Durum, Id);
        """;

    public const string KaldirSql = $"IF OBJECT_ID(N'dbo.{Tablo}') IS NOT NULL DROP TABLE dbo.{Tablo};";

    public const string KilitliOkuSql = $"""
        SELECT TOP (1) Id AS Value
        FROM dbo.{Tablo} WITH (UPDLOCK, READPAST, ROWLOCK)
        WHERE Durum = 0
        ORDER BY Id
        """;

    public const string KirayaVerSql = $"""
        WITH Siradaki AS (
            SELECT TOP (1) Id, Durum, KiraBitis
            FROM dbo.{Tablo} WITH (UPDLOCK, READPAST, ROWLOCK)
            WHERE Durum = 0 OR (Durum = 1 AND KiraBitis < @simdi)
            ORDER BY Id
        )
        UPDATE Siradaki SET Durum = 1, KiraBitis = @bitis
        OUTPUT inserted.Id AS Value;
        """;

    public DbSet<Is> Isler => Set<Is>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
        => modelBuilder.Entity<Is>(b =>
        {
            b.ToTable(Tablo);
            b.HasKey(x => x.Id);
        });
}
