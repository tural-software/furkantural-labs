using FurkanTural_Labs_Domain.Entities;
using FurkanTural_Labs_Persistence.Contexts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Lab_62_OverPosting;

public static class Uclar
{
    public static void Esle(WebApplication app)
    {
        app.MapPut("/minimal/varlik/update/{id:int}", async (int id, Blog yazi, LabsDbContext db) =>
        {
            yazi.Id = id;
            db.Update(yazi);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        app.MapPut("/minimal/varlik/attach/{id:int}", async (int id, Blog yazi, LabsDbContext db) =>
        {
            yazi.Id = id;
            db.Attach(yazi);
            db.Entry(yazi).Property(b => b.Title).IsModified = true;
            db.Entry(yazi).Property(b => b.Content).IsModified = true;
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        app.MapPut("/minimal/dar-dto/{id:int}", async (int id, YaziDuzenleme form, LabsDbContext db) =>
        {
            var yazi = await db.Blogs.SingleAsync(b => b.Id == id);
            yazi.Title = form.Title;
            yazi.Content = form.Content;
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        app.MapPut("/minimal/dar-dto/setvalues/{id:int}", async (int id, YaziDuzenleme form, LabsDbContext db) =>
        {
            var yazi = await db.Blogs.SingleAsync(b => b.Id == id);
            db.Entry(yazi).CurrentValues.SetValues(form);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        app.MapPut("/minimal/okuma-dto/elle/{id:int}", async (int id, YaziDto form, LabsDbContext db) =>
        {
            var yazi = await db.Blogs.SingleAsync(b => b.Id == id);
            yazi.Title = form.Title;
            yazi.Content = form.Content;
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        app.MapPut("/minimal/okuma-dto/setvalues/{id:int}", async (int id, YaziDto form, LabsDbContext db) =>
        {
            var yazi = await db.Blogs.SingleAsync(b => b.Id == id);
            db.Entry(yazi).CurrentValues.SetValues(form);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        app.MapPut("/minimal/kayit/setvalues/{id:int}", async (int id, YaziKaydi form, LabsDbContext db) =>
        {
            var yazi = await db.Blogs.SingleAsync(b => b.Id == id);
            db.Entry(yazi).CurrentValues.SetValues(form);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        app.MapPut("/minimal/kati-dto/{id:int}", async (int id, KatiYaziDuzenleme form, LabsDbContext db) =>
        {
            var yazi = await db.Blogs.SingleAsync(b => b.Id == id);
            yazi.Title = form.Title;
            yazi.Content = form.Content;
            await db.SaveChangesAsync();
            return Results.NoContent();
        });
    }
}
