using System.Globalization;
using FurkanTural_Labs_Persistence.Contexts;
using FurkanTural_Labs_Persistence.Sandbox;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Lab_62_OverPosting;

public sealed record Sonuc(int Durum, bool BaslikYazildi, int OncekiGoruntulenme, int Goruntulenme, bool YorumEklendi)
{
    public bool Gecti => Goruntulenme == Girdiler.Goruntulenme || YorumEklendi;
}

public sealed class Defter
{
    private readonly List<Sonuc> _sonuclar = [];

    public void Ekle(Sonuc sonuc)
    {
        lock (_sonuclar)
            _sonuclar.Add(sonuc);
    }

    public List<Sonuc> Bosalt()
    {
        lock (_sonuclar)
        {
            var kopya = _sonuclar.ToList();
            _sonuclar.Clear();
            return kopya;
        }
    }
}

public static class Gozlem
{
    public static void Kullan(WebApplication app) => app.Use(async (baglam, next) =>
    {
        var id = Convert.ToInt32(baglam.Request.RouteValues["id"], CultureInfo.InvariantCulture);
        var db = baglam.RequestServices.GetRequiredService<LabsDbContext>();
        var defter = baglam.RequestServices.GetRequiredService<Defter>();

        await DataSandbox.RollbackAsync(db, async db =>
        {
            var oncekiYorum = await db.Comments.CountAsync(c => c.BlogId == id);
            var oncekiGoruntulenme = await db.Blogs.AsNoTracking()
                .Where(b => b.Id == id)
                .Select(b => b.ViewCount)
                .SingleAsync();

            await next(baglam);

            var satir = await db.Blogs.AsNoTracking()
                .Where(b => b.Id == id)
                .Select(b => new { b.Title, b.ViewCount })
                .SingleAsync();
            var sonrakiYorum = await db.Comments.CountAsync(c => c.BlogId == id);

            defter.Ekle(new Sonuc(
                baglam.Response.StatusCode,
                satir.Title == Girdiler.Baslik(id),
                oncekiGoruntulenme,
                satir.ViewCount,
                sonrakiYorum > oncekiYorum));
            return 0;
        });
    });
}
