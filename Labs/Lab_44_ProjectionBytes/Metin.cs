using System.Text;
using System.Text.RegularExpressions;

namespace Lab_44_ProjectionBytes;

public static partial class Metin
{
    public const int IcerikUzunlugu = 16_000;
    public const int OzetUzunlugu = 160;
    public const int DakikadaKelime = 200;

    private static readonly string[] Paragraflar =
    [
        "Liste sayfası her istekte `YaziDeposu.SayfaGetirAsync` metodunu çağırıyor ve dönen her yazı için bir kart " +
        "çiziyor. Kartta başlık, tarih, **kısa bir özet** ve okuma süresi var; yazının kendisi kartta görünmüyor.",

        "## Kartın ihtiyacı\n\nBir kartın gösterdiği her alan `Yazi` varlığının küçük bir parçası: başlık birkaç " +
        "düzine karakter, özet en fazla yüz altmış karakter. Buna karşılık `Icerik` sütunu ortalama on altı bin " +
        "karakter taşıyor ve `nvarchar(max)` olarak saklanıyor.",

        "Sorgu tarafında `IQueryable<Yazi>` üzerine yazılan her `Select`, SQL'deki sütun listesini belirler. " +
        "Projeksiyon bir metot çağırıyorsa ve o metot varlığın tamamını istiyorsa, EF Core bütün sütunları okumak " +
        "zorunda kalır; çünkü metodun içini göremez.",

        "```csharp\nvar kartlar = await db.Yazilar\n    .OrderByDescending(y => y.Id)\n    .Select(y => y.ToListeKarti())\n" +
        "    .ToListAsync();\n```\n\nBu sorgu derlenir ve doğru kartları üretir. Ne hata verir ne de uyarı; farkı " +
        "yalnızca ağdan geçen bayt gösterir.",

        "Dapper tarafında durum değişmiyor: `SELECT *` yazan bir sorgu, eşlenen sınıfta karşılığı olmayan sütunları " +
        "da ağdan okur, sonra atar. Sınıftan `Icerik` özelliğini silmek, sütunun sunucudan gelmesini durdurmaz.",

        "Okuma süresi `KelimeSay` ile hesaplanıyor: dakikada iki yüz kelime varsayılıyor ve sonuç yukarı " +
        "yuvarlanıyor. Kelimeleri saymak için metnin **tamamı** gerekiyor; ilk yüz altmış karakter bu soruya " +
        "cevap veremez.",
    ];

    public static string Icerik(int sira)
    {
        var sb = new StringBuilder(IcerikUzunlugu + 1_000);
        for (var i = sira; sb.Length < IcerikUzunlugu; i++)
        {
            if (sb.Length > 0)
                sb.Append("\n\n");
            sb.Append(Paragraflar[i % Paragraflar.Length]);
        }

        return sb.ToString(0, IcerikUzunlugu);
    }

    public static string DuzMetin(string markdown)
    {
        var metin = KodBlogu().Replace(markdown, " ");
        metin = BaslikIsareti().Replace(metin, "");
        metin = Vurgu().Replace(metin, "");
        return Bosluk().Replace(metin, " ").Trim();
    }

    public static string Ozetle(string markdown)
    {
        var metin = DuzMetin(markdown);
        if (metin.Length <= OzetUzunlugu)
            return metin;

        var kesim = metin[..OzetUzunlugu];
        var bosluk = kesim.LastIndexOf(' ');
        return (bosluk > 0 ? kesim[..bosluk] : kesim) + "…";
    }

    public static int KelimeSay(string markdown)
        => markdown.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;

    public static int Dakika(int kelime)
        => Math.Max(1, (int)Math.Ceiling(kelime / (double)DakikadaKelime));

    [GeneratedRegex("```.*?```", RegexOptions.Singleline)]
    private static partial Regex KodBlogu();

    [GeneratedRegex(@"^#{1,6}[ \t]*", RegexOptions.Multiline)]
    private static partial Regex BaslikIsareti();

    [GeneratedRegex(@"\*\*|`")]
    private static partial Regex Vurgu();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Bosluk();
}
