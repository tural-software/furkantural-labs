using Dapper;
using FurkanTural_Labs_Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Lab_61_RawSqlInjection;

public sealed class BaslikSatiri
{
    public int Id { get; set; }

    public string Title { get; set; } = string.Empty;
}

public static class Sorgular
{
    public static async Task<int> RawInterpolasyonAsync(LabsDbContext db, string baslik)
        => (await db.Blogs.FromSqlRaw($"SELECT * FROM [Blogs] WHERE [Title] = N'{baslik}'").AsNoTracking().ToListAsync()).Count;

    public static async Task<int> RawHazirMetinAsync(LabsDbContext db, string baslik)
    {
        var sql = $"SELECT * FROM [Blogs] WHERE [Title] = N'{baslik}'";
        return (await db.Blogs.FromSqlRaw(sql).AsNoTracking().ToListAsync()).Count;
    }

    public static async Task<int> FromSqlAsync(LabsDbContext db, string baslik)
        => (await db.Blogs.FromSql($"SELECT * FROM [Blogs] WHERE [Title] = {baslik}").AsNoTracking().ToListAsync()).Count;

    public static async Task<int> RawYerTutucuAsync(LabsDbContext db, string baslik)
        => (await db.Blogs.FromSqlRaw("SELECT * FROM [Blogs] WHERE [Title] = {0}", baslik).AsNoTracking().ToListAsync()).Count;

    public static async Task<int> RawTirnakliYerTutucuAsync(LabsDbContext db, string baslik)
        => (await db.Blogs.FromSqlRaw("SELECT * FROM [Blogs] WHERE [Title] = N'{0}'", baslik).AsNoTracking().ToListAsync()).Count;

    public static async Task<int> DapperInterpolasyonAsync(LabsDbContext db, string baslik)
        => (await db.Database.GetDbConnection().QueryAsync<BaslikSatiri>(
            $"SELECT [Id], [Title] FROM [Blogs] WHERE [Title] = N'{baslik}'",
            transaction: Islem(db))).Count();

    public static async Task<int> DapperParametreAsync(LabsDbContext db, string baslik)
        => (await db.Database.GetDbConnection().QueryAsync<BaslikSatiri>(
            "SELECT [Id], [Title] FROM [Blogs] WHERE [Title] = @Baslik",
            new { Baslik = baslik },
            transaction: Islem(db))).Count();

    public static Task<int> ExecuteRawInterpolasyonAsync(LabsDbContext db, string baslik)
        => db.Database.ExecuteSqlRawAsync($"UPDATE [Blogs] SET [ViewCount] = [ViewCount] + 1 WHERE [Title] = N'{baslik}'");

    public static Task<int> ExecuteSqlAsync(LabsDbContext db, string baslik)
        => db.Database.ExecuteSqlAsync($"UPDATE [Blogs] SET [ViewCount] = [ViewCount] + 1 WHERE [Title] = {baslik}");

    public static async Task<int> SiralaFromSqlAsync(LabsDbContext db, string kolon)
        => (await db.Blogs.FromSql($"SELECT TOP (10) * FROM [Blogs] ORDER BY {kolon}").AsNoTracking().ToListAsync()).Count;

    public static async Task<int> SiralaBeyazListeAsync(LabsDbContext db, string kolon)
        => (await db.Blogs.FromSqlRaw(IlkOnSql(kolon)).AsNoTracking().ToListAsync()).Count;

    private static string IlkOnSql(string kolon)
        => "SELECT TOP (10) * FROM [Blogs] ORDER BY " + kolon switch
        {
            "Title" => "[Title]",
            "PublishedAt" => "[PublishedAt]",
            "ViewCount" => "[ViewCount]",
            _ => "[Id]"
        };

    private static System.Data.Common.DbTransaction Islem(LabsDbContext db)
        => db.Database.CurrentTransaction?.GetDbTransaction()
           ?? throw new InvalidOperationException("Dapper sorgusu korumalı işlemin dışında çalıştı.");
}
