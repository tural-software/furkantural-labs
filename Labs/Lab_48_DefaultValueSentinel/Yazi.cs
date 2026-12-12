using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Lab_48_DefaultValueSentinel;

public enum YaziDurumu
{
    Taslak = 0,
    Yayinda = 1
}

public sealed class Yazi
{
    public int Id { get; set; }
    public Guid Parti { get; set; }
    public string Baslik { get; set; } = "";
    public YaziDurumu Durum { get; set; }
    public int YorumSiniri { get; set; }
    public int OkunmaSayisi { get; set; }
    public bool YorumaAcik { get; set; }
}

public sealed class AlanliYazi
{
    private YaziDurumu? _durum;

    public int Id { get; set; }
    public Guid Parti { get; set; }
    public string Baslik { get; set; } = "";

    public YaziDurumu Durum
    {
        get => _durum ?? YaziDurumu.Yayinda;
        set => _durum = value;
    }

    public int YorumSiniri { get; set; }
    public int OkunmaSayisi { get; set; }
    public bool YorumaAcik { get; set; }
}

public enum Yapilandirma
{
    VarsayilanYok,
    DurumVarsayilani,
    YorumSiniriVarsayilani,
    OkunmaSayisiVarsayilani,
    YorumaAcikVarsayilani,
    YorumaAcikSqlVarsayilani,
    DurumSentinel,
    DurumNullableAlan
}

public sealed class YaziContext(DbContextOptions<YaziContext> options, Yapilandirma yapilandirma) : DbContext(options)
{
    public const string Tablo = "Lab48_Yazilar";

    public const string OlusturSql = $"""
        IF OBJECT_ID(N'dbo.{Tablo}') IS NOT NULL DROP TABLE dbo.{Tablo};
        CREATE TABLE dbo.{Tablo} (
            Id          int              IDENTITY(1, 1) NOT NULL CONSTRAINT PK_{Tablo} PRIMARY KEY,
            Parti       uniqueidentifier NOT NULL,
            Baslik      nvarchar(100)    NOT NULL,
            Durum       int              NOT NULL CONSTRAINT DF_{Tablo}_Durum DEFAULT (1),
            YorumSiniri int              NOT NULL CONSTRAINT DF_{Tablo}_YorumSiniri DEFAULT (50),
            OkunmaSayisi int             NOT NULL CONSTRAINT DF_{Tablo}_OkunmaSayisi DEFAULT (0),
            YorumaAcik  bit              NOT NULL CONSTRAINT DF_{Tablo}_YorumaAcik DEFAULT (CONVERT(bit, 1))
        );
        """;

    public const string KaldirSql = $"IF OBJECT_ID(N'dbo.{Tablo}') IS NOT NULL DROP TABLE dbo.{Tablo};";

    public Yapilandirma Yapilandirma { get; } = yapilandirma;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        if (Yapilandirma == Yapilandirma.DurumNullableAlan)
        {
            modelBuilder.Entity<AlanliYazi>(b =>
            {
                Esle(b);
                b.Property(x => x.Durum).HasDefaultValue(YaziDurumu.Yayinda);
            });
            return;
        }

        modelBuilder.Entity<Yazi>(b =>
        {
            Esle(b);
            switch (Yapilandirma)
            {
                case Yapilandirma.DurumVarsayilani:
                    b.Property(x => x.Durum).HasDefaultValue(YaziDurumu.Yayinda);
                    break;
                case Yapilandirma.YorumSiniriVarsayilani:
                    b.Property(x => x.YorumSiniri).HasDefaultValue(50);
                    break;
                case Yapilandirma.OkunmaSayisiVarsayilani:
                    b.Property(x => x.OkunmaSayisi).HasDefaultValue(0);
                    break;
                case Yapilandirma.YorumaAcikVarsayilani:
                    b.Property(x => x.YorumaAcik).HasDefaultValue(true);
                    break;
                case Yapilandirma.YorumaAcikSqlVarsayilani:
                    b.Property(x => x.YorumaAcik).HasDefaultValueSql("CONVERT(bit, 1)");
                    break;
                case Yapilandirma.DurumSentinel:
                    b.Property(x => x.Durum).HasDefaultValue(YaziDurumu.Yayinda).HasSentinel(YaziDurumu.Yayinda);
                    break;
            }
        });
    }

    private static void Esle<T>(EntityTypeBuilder<T> b) where T : class
    {
        b.ToTable(Tablo);
        b.HasKey("Id");
        b.Property<string>("Baslik").HasMaxLength(100);
    }
}

public sealed class YapilandirmaAnahtari : IModelCacheKeyFactory
{
    public object Create(DbContext context, bool designTime)
        => (context.GetType(), ((YaziContext)context).Yapilandirma, designTime);
}
