using System.Globalization;
using Microsoft.EntityFrameworkCore;

namespace Lab_46_IndexSeek;

public sealed class Gunluk
{
    public int Id { get; set; }
    public DateTime Tarih { get; set; }
    public string Seviye { get; set; } = "";
    public string Kaynak { get; set; } = "";
    public string Mesaj { get; set; } = "";
}

public sealed class IndeksYapisi
{
    public int Derinlik { get; init; }
    public int YaprakSayfa { get; init; }
    public int TumSayfa { get; init; }
}

public static class Veri
{
    public const int GunlukKayit = 100;
    public const int GunSayisi = 500;
    public const int Toplam = GunlukKayit * GunSayisi;
    public const int DakikaAraligi = 14;

    public static readonly DateTime IlkGun = new(2025, 1, 1);
    public static readonly DateTime OrnekGun = new(2025, 3, 5);
    public static readonly DateTime OrnekAy = new(2025, 3, 1);

    public static DateTime Tarih(int n)
        => IlkGun.AddDays((n - 1) / GunlukKayit).AddMinutes((n - 1) % GunlukKayit * DakikaAraligi);

    public static int Arasinda(DateTime baslangic, DateTime bitis)
        => Enumerable.Range(1, Toplam).Count(n => Tarih(n) >= baslangic && Tarih(n) < bitis);

    public static void Dogrula()
    {
        if (GunlukKayit * DakikaAraligi >= 24 * 60)
            throw new InvalidOperationException("Bir günün kayıtları ertesi güne taşmamalı.");

        if (Enumerable.Range(1, Toplam).Select(Tarih).Distinct().Count() != Toplam)
            throw new InvalidOperationException("Her kaydın tarihi tekil olmalı.");
    }
}

public sealed class GunlukContext(DbContextOptions<GunlukContext> options) : DbContext(options)
{
    public const string Tablo = "Lab46_IndeksGunlukler";
    public const string BirincilAnahtar = "PK_Lab46_IndeksGunlukler";
    public const string TarihIndeksi = "IX_Lab46_IndeksGunlukler_Tarih";
    public const string KapsayanIndeks = "IX_Lab46_IndeksGunlukler_Tarih_Seviye";

    public const string OlusturSql = $"""
        IF OBJECT_ID(N'dbo.{Tablo}') IS NOT NULL DROP TABLE dbo.{Tablo};
        CREATE TABLE dbo.{Tablo} (
            Id     int            NOT NULL CONSTRAINT {BirincilAnahtar} PRIMARY KEY CLUSTERED,
            Tarih  datetime2      NOT NULL,
            Seviye nvarchar(50)   NOT NULL,
            Kaynak nvarchar(200)  NOT NULL,
            Mesaj  nvarchar(1000) NOT NULL
        );
        """;

    public static readonly string DoldurSql = $"""
        WITH Sayilar AS (
            SELECT TOP ({Veri.Toplam}) CAST(ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS int) AS n
            FROM sys.all_columns AS a CROSS JOIN sys.all_columns AS b
        )
        INSERT INTO dbo.{Tablo} (Id, Tarih, Seviye, Kaynak, Mesaj)
        SELECT n,
               DATEADD(MINUTE, (n - 1) % {Veri.GunlukKayit} * {Veri.DakikaAraligi},
                   DATEADD(DAY, (n - 1) / {Veri.GunlukKayit},
                       CAST('{Veri.IlkGun.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}' AS datetime2))),
               CHOOSE(n % 4 + 1, N'Error', N'Information', N'Warning', N'Debug'),
               CONCAT(N'FurkanTural_API.Controllers.',
                   CHOOSE(n % 5 + 1, N'Blog', N'Comment', N'Category', N'Newsletter', N'User'), N'Controller'),
               CONCAT(N'İstek ', n, N' işlendi; ', REPLICATE(N'ayrıntı ', 35))
        FROM Sayilar;
        """;

    public const string KaldirSql = $"IF OBJECT_ID(N'dbo.{Tablo}') IS NOT NULL DROP TABLE dbo.{Tablo};";

    public const string TarihIndeksiSql = $"CREATE INDEX {TarihIndeksi} ON dbo.{Tablo} (Tarih) WITH (MAXDOP = 1);";

    public const string TarihIndeksiniKaldirSql = $"DROP INDEX {TarihIndeksi} ON dbo.{Tablo};";

    public const string KapsayanIndeksSql = $"CREATE INDEX {KapsayanIndeks} ON dbo.{Tablo} (Tarih) INCLUDE (Seviye) WITH (MAXDOP = 1);";

    public static FormattableString YapiSql(string indeks) => $"""
        SELECT CAST(MAX(s.index_depth) AS int) AS Derinlik,
               CAST(SUM(CASE WHEN s.index_level = 0 THEN s.page_count ELSE 0 END) AS int) AS YaprakSayfa,
               CAST(SUM(s.page_count) AS int) AS TumSayfa
        FROM sys.indexes AS i
        CROSS APPLY sys.dm_db_index_physical_stats(DB_ID(), i.object_id, i.index_id, NULL, 'DETAILED') AS s
        WHERE i.object_id = OBJECT_ID({"dbo." + Tablo}) AND i.name = {indeks}
          AND s.alloc_unit_type_desc = 'IN_ROW_DATA'
        """;

    public DbSet<Gunluk> Gunlukler => Set<Gunluk>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
        => modelBuilder.Entity<Gunluk>(b =>
        {
            b.ToTable(Tablo);
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Seviye).HasMaxLength(50);
            b.Property(x => x.Kaynak).HasMaxLength(200);
            b.Property(x => x.Mesaj).HasMaxLength(1000);
        });
}
