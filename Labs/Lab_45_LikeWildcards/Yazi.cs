using Microsoft.EntityFrameworkCore;

namespace Lab_45_LikeWildcards;

public sealed class Yazi
{
    public int Id { get; set; }
    public string Baslik { get; set; } = "";
}

public static class Basliklar
{
    public const int Toplam = 100;
    public const int YuzdeIceren = 3;
    public const int AltCizgiIceren = 4;
    public const int AuthorizeIceren = 1;
    public const int TempIceren = 1;
    public const int TersBoluIceren = 1;

    public const string Yuzde = "%";
    public const string AltCizgi = "_";
    public const string Authorize = "[Authorize]";
    public const string Temp = @"C:\Temp";
    public const string TersBolu = @"\";

    private static readonly string[] Ozel =
    [
        "Test Kapsamı %100 Olunca Hatalar Neden Bitmiyor",
        "Önbellek İsabeti %95, Gecikme Neden Düşmedi",
        "İşlemci %80'deyken Ölçeklemek Neden Geç Kalır",
        "snake_case Sütun Adları ve EF Core Eşlemesi",
        "ASPNETCORE_ENVIRONMENT Değeri Nereden Okunur",
        "__EFMigrationsHistory Tablosu Neden Kilitlenir",
        "max_length Kısıtı Veritabanına Neden Yansımadı",
        "[Authorize] Özniteliği Neden Çalışmadı",
        "[ApiController] ile Model Doğrulama Akışı",
        @"C:\Temp Klasörü Yayında Neden Boş",
    ];

    private static readonly string[] Konular =
    [
        "Sorgu Planı", "Önbellek Süresi", "Bağlantı Havuzu", "İstek Hattı", "Kuyruk İşçisi",
        "Oturum Anahtarı", "Sayfa Boyutu", "Dizin Seçimi", "Hata Yakalama",
    ];

    public static List<Yazi> Olustur()
    {
        var siradan = Enumerable.Range(1, Toplam - Ozel.Length)
            .Select(i => $"{Konular[i % Konular.Length]} Üzerine Not {i:00}");

        var yazilar = Ozel.Concat(siradan)
            .Select((baslik, i) => new Yazi { Id = i + 1, Baslik = baslik })
            .ToList();

        Dogrula(yazilar);
        return yazilar;
    }

    public static int[] Iceren(IEnumerable<Yazi> yazilar, string aranan)
        => yazilar
            .Where(y => y.Baslik.Contains(aranan, StringComparison.OrdinalIgnoreCase))
            .Select(y => y.Id)
            .Order()
            .ToArray();

    private static void Dogrula(List<Yazi> yazilar)
    {
        Esit(yazilar.Count, Toplam, "yazı");
        Esit(Iceren(yazilar, Yuzde).Length, YuzdeIceren, $"'{Yuzde}' içeren başlık");
        Esit(Iceren(yazilar, AltCizgi).Length, AltCizgiIceren, $"'{AltCizgi}' içeren başlık");
        Esit(Iceren(yazilar, Authorize).Length, AuthorizeIceren, $"'{Authorize}' içeren başlık");
        Esit(Iceren(yazilar, Temp).Length, TempIceren, $"'{Temp}' içeren başlık");
        Esit(Iceren(yazilar, TersBolu).Length, TersBoluIceren, $"'{TersBolu}' içeren başlık");
        Esit(yazilar.Count(y => y.Baslik.IndexOfAny(['a', 'e']) >= 0), Toplam, "a ya da e harfi geçen başlık");
    }

    private static void Esit(int bulunan, int beklenen, string ne)
    {
        if (bulunan != beklenen)
            throw new InvalidOperationException($"Tohum verisinde {beklenen} {ne} olmalıydı, {bulunan} var.");
    }
}

public static class Desen
{
    public static string Ham(string aranan) => $"%{aranan}%";

    public static string TersBoluyle(string aranan)
    {
        var desen = new System.Text.StringBuilder(aranan.Length + 2).Append('%');

        foreach (var harf in aranan)
        {
            if (harf is '\\' or '%' or '_' or '[')
                desen.Append('\\');

            desen.Append(harf);
        }

        return desen.Append('%').ToString();
    }

    public static string KoseliParantezle(string aranan)
        => "%" + aranan.Replace("[", "[[]").Replace("%", "[%]").Replace("_", "[_]") + "%";
}

public sealed class YaziContext(DbContextOptions<YaziContext> options) : DbContext(options)
{
    public const string Tablo = "Lab45_JokerYazilar";
    public const string Harmanlama = "SQL_Latin1_General_CP1_CI_AS";

    public const string OlusturSql = $"""
        IF OBJECT_ID(N'dbo.{Tablo}') IS NOT NULL DROP TABLE dbo.{Tablo};
        CREATE TABLE dbo.{Tablo} (
            Id     int           NOT NULL PRIMARY KEY,
            Baslik nvarchar(200) COLLATE {Harmanlama} NOT NULL
        );
        """;

    public const string KaldirSql = $"IF OBJECT_ID(N'dbo.{Tablo}') IS NOT NULL DROP TABLE dbo.{Tablo};";

    public const string HamSql = $"SELECT Id FROM dbo.{Tablo} WHERE Baslik LIKE '%' + @Aranan + '%'";

    public const string DesenSql = $"SELECT Id FROM dbo.{Tablo} WHERE Baslik LIKE @Desen";

    public const string KacisliDesenSql = $@"SELECT Id FROM dbo.{Tablo} WHERE Baslik LIKE @Desen ESCAPE '\'";

    public DbSet<Yazi> Yazilar => Set<Yazi>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
        => modelBuilder.Entity<Yazi>(b =>
        {
            b.ToTable(Tablo);
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Baslik).HasMaxLength(200).UseCollation(Harmanlama);
        });
}
