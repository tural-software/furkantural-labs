using FurkanTural_Labs_Domain.Entities;
using FurkanTural_Labs_Persistence.Contexts;
using Microsoft.AspNetCore.Mvc;

namespace Lab_62_OverPosting;

[Route("mvc/form")]
public sealed class YaziFormController(LabsDbContext db) : ControllerBase
{
    [HttpPost("{id:int}")]
    public async Task<IActionResult> Duzenle(int id, Blog yazi)
    {
        if (id != yazi.Id)
            return NotFound();

        db.Update(yazi);
        await db.SaveChangesAsync();
        return NoContent();
    }

    [HttpPost("bind/{id:int}")]
    public async Task<IActionResult> DuzenleBind(int id, [Bind("Id,Title,Content")] Blog yazi)
    {
        if (id != yazi.Id)
            return NotFound();

        db.Update(yazi);
        await db.SaveChangesAsync();
        return NoContent();
    }
}

[ApiController]
[Route("mvc/api")]
public sealed class YaziApiController(LabsDbContext db) : ControllerBase
{
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Duzenle(int id, [Bind("Id,Title,Content")] Blog yazi)
    {
        if (id != yazi.Id)
            return NotFound();

        db.Update(yazi);
        await db.SaveChangesAsync();
        return NoContent();
    }
}
