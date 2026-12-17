using System.Text.Json.Serialization;

namespace Lab_62_OverPosting;

public sealed class YaziDuzenleme
{
    public string Title { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
}

public sealed class YaziDto
{
    public string Title { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
    public int ViewCount { get; set; }
}

public sealed record YaziKaydi(string Title, string Content, int ViewCount);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class KatiYaziDuzenleme
{
    public string Title { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
}
