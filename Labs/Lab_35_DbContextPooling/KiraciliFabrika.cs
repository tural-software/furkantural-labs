using Microsoft.EntityFrameworkCore;

namespace Lab_35_DbContextPooling;

public sealed class KiraciliFabrika(IDbContextFactory<NotContext> havuz, IstekBaglami baglam)
{
    public NotContext CreateDbContext()
    {
        var db = havuz.CreateDbContext();
        db.KiraciId = baglam.Kiraci;
        return db;
    }
}
