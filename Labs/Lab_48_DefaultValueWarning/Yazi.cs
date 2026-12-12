using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Lab_48_DefaultValueWarning;

public enum YaziDurumu
{
    Taslak = 0,
    Yayinda = 1
}

public sealed class Yazi
{
    public int Id { get; set; }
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
    DurumNullableAlan,
    UcVarsayilan
}

public sealed class YaziContext(DbContextOptions<YaziContext> options, Yapilandirma yapilandirma) : DbContext(options)
{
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
            if (Yapilandirma is Yapilandirma.DurumVarsayilani or Yapilandirma.UcVarsayilan)
                b.Property(x => x.Durum).HasDefaultValue(YaziDurumu.Yayinda);
            if (Yapilandirma is Yapilandirma.YorumSiniriVarsayilani or Yapilandirma.UcVarsayilan)
                b.Property(x => x.YorumSiniri).HasDefaultValue(50);
            if (Yapilandirma is Yapilandirma.OkunmaSayisiVarsayilani)
                b.Property(x => x.OkunmaSayisi).HasDefaultValue(0);
            if (Yapilandirma is Yapilandirma.YorumaAcikVarsayilani)
                b.Property(x => x.YorumaAcik).HasDefaultValue(true);
            if (Yapilandirma is Yapilandirma.YorumaAcikSqlVarsayilani or Yapilandirma.UcVarsayilan)
                b.Property(x => x.YorumaAcik).HasDefaultValueSql("CONVERT(bit, 1)");
            if (Yapilandirma is Yapilandirma.DurumSentinel)
                b.Property(x => x.Durum).HasDefaultValue(YaziDurumu.Yayinda).HasSentinel(YaziDurumu.Yayinda);
        });
    }

    private static void Esle<T>(EntityTypeBuilder<T> b) where T : class
    {
        b.ToTable("Lab48_Yazilar");
        b.HasKey("Id");
        b.Property<string>("Baslik").HasMaxLength(100);
    }
}

public sealed class YapilandirmaAnahtari : IModelCacheKeyFactory
{
    public object Create(DbContext context, bool designTime)
        => (context.GetType(), ((YaziContext)context).Yapilandirma, designTime);
}
