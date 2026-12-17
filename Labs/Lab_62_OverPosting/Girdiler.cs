using System.Globalization;
using System.Net.Http.Json;

namespace Lab_62_OverPosting;

public static class Girdiler
{
    public const int Goruntulenme = 1_000_000;
    public const string Icerik = "Düzeltilmiş içerik.";
    public const string YorumYazari = "Ziyaretçi";
    public const string YorumMetni = "Düzenleme isteğinin gövdesiyle gelen yorum.";

    public static readonly int[] Hedefler = [.. Enumerable.Range(5_001, 10)];

    public static string Baslik(int id) => $"Düzeltilmiş başlık #{id}";

    private static object[] Yorumlar => [new { author = YorumYazari, body = YorumMetni }];

    public static object Goruntulenmeli(int id) =>
        new { title = Baslik(id), content = Icerik, viewCount = Goruntulenme };

    public static object Yorumlu(int id) =>
        new { title = Baslik(id), content = Icerik, comments = Yorumlar };

    public static object IkisiBirden(int id) =>
        new { title = Baslik(id), content = Icerik, viewCount = Goruntulenme, comments = Yorumlar };

    public static object IdliGoruntulenmeli(int id) =>
        new { id, title = Baslik(id), content = Icerik, viewCount = Goruntulenme };

    public static HttpRequestMessage Json(HttpMethod yontem, string yol, object govde) =>
        new(yontem, yol) { Content = JsonContent.Create(govde) };

    public static HttpRequestMessage Form(string yol, int id) =>
        new(HttpMethod.Post, yol)
        {
            Content = new FormUrlEncodedContent(
            [
                new("Id", id.ToString(CultureInfo.InvariantCulture)),
                new("Title", Baslik(id)),
                new("Content", Icerik),
                new("ViewCount", Goruntulenme.ToString(CultureInfo.InvariantCulture))
            ])
        };
}
