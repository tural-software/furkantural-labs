using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;

namespace Lab_45_SearchCollation;

public sealed class Yazi
{
    public int Id { get; set; }
    public string Baslik { get; set; } = "";
}

public static class Basliklar
{
    public const int Toplam = 100;
    public const int NetIceren = 12;
    public const int BuyukIstekIceren = 6;
    public const int KucukIstekIceren = 4;

    private static readonly string[] Net =
    [
        ".NET 10'da sorgu planı önbelleği",
        ".NET çalışma zamanında bellek sızıntısı",
        ".NET uygulamasında yapılandırma katmanları",
        ".NET kabında kapsam ömrü",
        ".NET'te akış okuma",
        ".NET derleyicisinin ürettiği durum makinesi",
        ".NET uygulamasını kapsayıcıda çalıştırmak",
        ".NET'te sayısal biçimlendirme",
        ".NET günlük kayıtlarında seviye seçimi",
        ".NET kaynak üreticileri",
        ".NET'te zamanlayıcı seçimi",
        ".NET yayınında kırpma uyarıları",
    ];

    private static readonly string[] BuyukIstek =
    [
        "İstek hattında ara katman sırası",
        "İstek gövdesini iki kez okumak",
        "İstek zaman aşımı nereden gelir",
        "İstek başlıklarında büyük harf",
        "İstek kimliğini günlüğe taşımak",
        "İstek sınırlamada kayan pencere",
    ];

    private static readonly string[] KucukIstek =
    [
        "Her istek için yeni bir kapsam açılır",
        "Eşzamanlı istek sayısını ölçmek",
        "Yavaş istek uyarısı kurmak",
        "Tekrarlanan istek neden çift kayıt açar",
    ];

    private static readonly string[] Konular =
    [
        "Sorgu planı", "Önbellek süresi", "Bağlantı havuzu", "Kuyruk işçisi", "Oturum anahtarı",
        "Sayfa boyutu", "Dizin seçimi", "Hata yakalama", "Kod incelemesi",
    ];

    public static Grup Olustur()
    {
        var siradan = Enumerable.Range(1, Toplam - Net.Length - BuyukIstek.Length - KucukIstek.Length)
            .Select(i => $"{Konular[i % Konular.Length]} üzerine not {i:00}");

        var yazilar = Net.Concat(BuyukIstek).Concat(KucukIstek).Concat(siradan)
            .Select((baslik, i) => new Yazi { Id = i + 1, Baslik = baslik })
            .ToList();

        int[] Idler(string[] basliklar) => yazilar.Where(y => basliklar.Contains(y.Baslik)).Select(y => y.Id).ToArray();

        var grup = new Grup(yazilar, Idler(Net), Idler(BuyukIstek), Idler(KucukIstek));
        Dogrula(grup);
        return grup;
    }

    private static void Dogrula(Grup grup)
    {
        Esit(grup.Yazilar.Count, Toplam, "yazı");
        Esit(grup.Net.Length, NetIceren, "'.NET' içeren başlık");
        Esit(grup.BuyukIstek.Length, BuyukIstekIceren, "'İstek' ile başlayan başlık");
        Esit(grup.KucukIstek.Length, KucukIstekIceren, "küçük harfle 'istek' içeren başlık");

        Esit(grup.Yazilar.Count(y => Sade(y.Baslik).Contains("net")), NetIceren,
            "harf ve işaret farkı silinince 'net' içeren başlık");
        Esit(grup.Yazilar.Count(y => Sade(y.Baslik).Contains("istek")), BuyukIstekIceren + KucukIstekIceren,
            "harf ve işaret farkı silinince 'istek' içeren başlık");
    }

    private static string Sade(string metin)
    {
        var ayrik = metin.Replace('ı', 'i').Normalize(NormalizationForm.FormD);
        var sade = new StringBuilder(ayrik.Length);

        foreach (var harf in ayrik)
            if (CharUnicodeInfo.GetUnicodeCategory(harf) != UnicodeCategory.NonSpacingMark)
                sade.Append(harf);

        return sade.ToString().ToLowerInvariant();
    }

    private static void Esit(int bulunan, int beklenen, string ne)
    {
        if (bulunan != beklenen)
            throw new InvalidOperationException($"Tohum verisinde {beklenen} {ne} olmalıydı, {bulunan} var.");
    }
}

public sealed record Grup(List<Yazi> Yazilar, int[] Net, int[] BuyukIstek, int[] KucukIstek);

public sealed class YaziContext(DbContextOptions<YaziContext> options) : DbContext(options)
{
    public const string Tablo = "Lab45_HarmanlamaYazilar";
    public const string SutunHarmanlamasi = "SQL_Latin1_General_CP1_CI_AS";
    public const string Turkce = "Turkish_100_CI_AS";
    public const string AksanDuyarsiz = "Latin1_General_100_CI_AI";

    public const string OlusturSql = $"""
        IF OBJECT_ID(N'dbo.{Tablo}') IS NOT NULL DROP TABLE dbo.{Tablo};
        CREATE TABLE dbo.{Tablo} (
            Id     int           NOT NULL PRIMARY KEY,
            Baslik nvarchar(200) COLLATE {SutunHarmanlamasi} NOT NULL
        );
        """;

    public const string KaldirSql = $"IF OBJECT_ID(N'dbo.{Tablo}') IS NOT NULL DROP TABLE dbo.{Tablo};";

    public DbSet<Yazi> Yazilar => Set<Yazi>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
        => modelBuilder.Entity<Yazi>(b =>
        {
            b.ToTable(Tablo);
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Baslik).HasMaxLength(200).UseCollation(SutunHarmanlamasi);
        });
}
