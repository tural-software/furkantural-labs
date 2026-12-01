using Microsoft.AspNetCore.Mvc;

namespace Lab_36_ModelValidation;

[Route("mvc/korumasiz")]
public sealed class KorumasizSiparisController(IslemSayaci sayac) : ControllerBase
{
    [HttpPost]
    public IActionResult Olustur([FromBody] SiparisIstegi istek)
    {
        if (!ModelState.IsValid)
            sayac.GecersizModelGordu();

        sayac.Isle();
        return Ok();
    }
}

[ApiController]
[Route("mvc/korumali")]
public sealed class KorumaliSiparisController(IslemSayaci sayac) : ControllerBase
{
    [HttpPost]
    public IActionResult Olustur(SiparisIstegi istek)
    {
        sayac.Isle();
        return Ok();
    }
}
