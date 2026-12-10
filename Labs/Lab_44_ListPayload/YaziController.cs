using Microsoft.AspNetCore.Mvc;

namespace Lab_44_ListPayload;

public sealed record ListeVerisi(List<YaziDto> Yazilar);

[Route("mvc")]
public sealed class YaziController(ListeVerisi veri) : Controller
{
    [HttpGet("ok")]
    public IActionResult OkIle() => Ok(veri.Yazilar);

    [HttpGet("json")]
    public IActionResult JsonIle() => Json(veri.Yazilar);
}
