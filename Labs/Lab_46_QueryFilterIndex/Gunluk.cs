using System.Globalization;
using Microsoft.EntityFrameworkCore;

namespace Lab_46_QueryFilterIndex;

public sealed class Gunluk
{
    public int Id { get; set; }
    public DateTime Tarih { get; set; }
    public string Seviye { get; set; } = "";
    public string Kaynak { get; set; } = "";
    public string Mesaj { get; set; } = "";
    public bool IsDeleted { get; set; }
    public bool IsActive { get; set; }
}

public sealed class IndeksYapisi
{
    public int Derinlik { get; init; }
    public int YaprakSayfa { get; init; }
    public int TumSayfa { get; init; }
    public int Kayit { get; init; }
}

public static class Veri
{
    public const int GunlukKayit = 100;
    public const int GunSayisi = 500;
    public const int Toplam = GunlukKayit * GunSayisi;
    public const int DakikaAraligi = 14;
    public const int SilinmeAraligi = 20;

    public static readonly DateTime IlkGun = new(2025, 1, 1);
    public static readonly DateTime OrnekAy = new(2025, 3, 1);

    public static DateTime Tarih(int n)
        => IlkGun.AddDays((n - 1) / GunlukKayit).AddMinutes((n - 1) % GunlukKayit * DakikaAraligi);

    public static bool Silindi(int n) => n % SilinmeAraligi == 0;

    public static IEnumerable<int> Kayitlar => Enumerable.Range(1, Toplam);

    public static int Canli => Kayitlar.Count(n => !Silindi(n));

    public static int Arasinda(DateTime baslangic, DateTime bitis, bool silinenlerDahil)
        => Kayitlar.Count(n => Tarih(n) >= baslangic && Tarih(n) < bitis && (silinenlerDahil || !Silindi(n)));

    public static int[] SonCanlilar(int adet)
        => Kayitlar.OrderByDescending(Tarih).Where(n => !Silindi(n)).Take(adet).ToArray();

    public static int SonCanlilarIcinIncelenen(int adet)
    {
        var incelenen = 0;
        var canli = 0;
        foreach (var n in Kayitlar.OrderByDescending(Tarih))
        {
            incelenen++;
            if (!Silindi(n) && ++canli == adet) break;
        }

        return incelenen;
    }

    public static void Dogrula()
    {
        if (GunlukKayit * DakikaAraligi >= 24 * 60)
            throw new InvalidOperationException("Bir günün kayıtları ertesi güne taşmamalı.");

        if (Kayitlar.Select(Tarih).Distinct().Count() != Toplam)
            throw new InvalidOperationException("Her kaydın tarihi tekil olmalı.");
    }
}

public sealed class GunlukContext(DbContextOptions<GunlukContext> options) : DbContext(options)
{
    public const string Tablo = "Lab46_SuzgecGunlukler";
    public const string BirincilAnahtar = "PK_Lab46_SuzgecGunlukler";
    public const string TarihIndeksi = "IX_Lab46_SuzgecGunlukler_Tarih";
    public const string KapsayanIndeks = "IX_Lab46_SuzgecGunlukler_Tarih_Seviye";
    public const string GenisIndeks = "IX_Lab46_SuzgecGunlukler_Tarih_Seviye_Durum";
    public const string SuzulmusIndeks = "IX_Lab46_SuzgecGunlukler_Tarih_Seviye_Canli";

    public const string OlusturSql = $"""
        IF OBJECT_ID(N'dbo.{Tablo}') IS NOT NULL DROP TABLE dbo.{Tablo};
        CREATE TABLE dbo.{Tablo} (
            Id        int            NOT NULL CONSTRAINT {BirincilAnahtar} PRIMARY KEY CLUSTERED,
            Tarih     datetime2      NOT NULL,
            Seviye    nvarchar(50)   NOT NULL,
            Kaynak    nvarchar(200)  NOT NULL,
            Mesaj     nvarchar(1000) NOT NULL,
            IsDeleted bit            NOT NULL,
            IsActive  bit            NOT NULL
        );
        """;

    public static readonly string DoldurSql = $"""
        WITH Sayilar AS (
            SELECT TOP ({Veri.Toplam}) CAST(ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS int) AS n
            FROM sys.all_columns AS a CROSS JOIN sys.all_columns AS b
        )
        INSERT INTO dbo.{Tablo} (Id, Tarih, Seviye, Kaynak, Mesaj, IsDeleted, IsActive)
        SELECT n,
               DATEADD(MINUTE, (n - 1) % {Veri.GunlukKayit} * {Veri.DakikaAraligi},
                   DATEADD(DAY, (n - 1) / {Veri.GunlukKayit},
                       CAST('{Veri.IlkGun.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}' AS datetime2))),
               CHOOSE(n % 4 + 1, N'Error', N'Information', N'Warning', N'Debug'),
               CONCAT(N'FurkanTural_API.Controllers.',
                   CHOOSE(n % 5 + 1, N'Blog', N'Comment', N'Category', N'Newsletter', N'User'), N'Controller'),
               CONCAT(N'İstek ', n, N' işlendi; ', REPLICATE(N'ayrıntı ', 35)),
               CASE WHEN n % {Veri.SilinmeAraligi} = 0 THEN 1 ELSE 0 END,
               1
        FROM Sayilar;
        """;

    public const string KaldirSql = $"IF OBJECT_ID(N'dbo.{Tablo}') IS NOT NULL DROP TABLE dbo.{Tablo};";

    public const string TarihIndeksiSql = $"CREATE INDEX {TarihIndeksi} ON dbo.{Tablo} (Tarih) WITH (MAXDOP = 1);";

    public const string KapsayanIndeksSql = $"CREATE INDEX {KapsayanIndeks} ON dbo.{Tablo} (Tarih) INCLUDE (Seviye) WITH (MAXDOP = 1);";

    public const string GenisIndeksSql =
        $"CREATE INDEX {GenisIndeks} ON dbo.{Tablo} (Tarih) INCLUDE (Seviye, IsDeleted, IsActive) WITH (MAXDOP = 1);";

    public const string SuzulmusIndeksSql =
        $"CREATE INDEX {SuzulmusIndeks} ON dbo.{Tablo} (Tarih) INCLUDE (Seviye) WHERE IsDeleted = 0 AND IsActive = 1 WITH (MAXDOP = 1);";

    public static string KaldirIndeksSql(string indeks) => $"DROP INDEX {indeks} ON dbo.{Tablo};";

    public static FormattableString YapiSql(string indeks) => $"""
        SELECT CAST(MAX(s.index_depth) AS int) AS Derinlik,
               CAST(SUM(CASE WHEN s.index_level = 0 THEN s.page_count ELSE 0 END) AS int) AS YaprakSayfa,
               CAST(SUM(s.page_count) AS int) AS TumSayfa,
               CAST(SUM(CASE WHEN s.index_level = 0 THEN s.record_count ELSE 0 END) AS int) AS Kayit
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
            b.HasQueryFilter(x => !x.IsDeleted && x.IsActive);
        });
}
