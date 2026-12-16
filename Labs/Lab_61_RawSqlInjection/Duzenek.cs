using FurkanTural_Labs_Persistence.Contexts;
using FurkanTural_Labs_Persistence.Registration;
using FurkanTural_Labs_Persistence.Sandbox;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Lab_61_RawSqlInjection;

public static class Girdiler
{
    public const int KesmeliYaziId = 42;
    public const string SiradanBaslik = "Laboratuvar yazısı #00007";
    public const string KesmeliBaslik = "EF Core'da Ham SQL";
    public const string HepsiniGetir = "x' OR '1'='1";
    public const string PespeseKomut = "x'; UPDATE [Blogs] SET [ViewCount] = -1; --";
    public const int Isaret = -1;
    public const string SiralamaKolonu = "Title";
    public const int ParametreAdliYaziId = 99;
    public const string ParametreAdi = "@p0";
    public const string OlmayanBaslik = "Bu başlıkta yazı yok";
}

public sealed class Duzenek(IServiceProvider provider)
{
    private readonly List<(string Senaryo, IReadOnlyList<SqlError> Hatalar)> _yakalananlar = [];

    public Task<int> SatirAsync(Func<LabsDbContext, Task<int>> sorgu, Func<LabsDbContext, Task>? hazirlik = null)
        => provider.ScopedAsync(db => DataSandbox.RollbackAsync(db, async korumali =>
        {
            await korumali.Blogs
                .Where(b => b.Id == Girdiler.KesmeliYaziId)
                .ExecuteUpdateAsync(s => s.SetProperty(b => b.Title, Girdiler.KesmeliBaslik));

            var oncedenIsaretli = await korumali.Blogs.CountAsync(b => b.ViewCount == Girdiler.Isaret);
            if (oncedenIsaretli != 0)
                throw new InvalidOperationException($"Tohumda işaretli satır var: {oncedenIsaretli}.");

            if (hazirlik is not null)
                await hazirlik(korumali);

            return await sorgu(korumali);
        }));

    public Task<int> IsaretlenenAsync(string senaryo, Func<LabsDbContext, Task<int>> sorgu, int beklenenOkuma)
        => SatirAsync(async db =>
        {
            var okunan = await sorgu(db);
            if (okunan != beklenenOkuma)
                throw new InvalidOperationException(
                    $"{senaryo}: okuma sorgusunun {beklenenOkuma} satır döndürmesi bekleniyordu, {okunan} döndürdü.");

            return await db.Blogs.CountAsync(b => b.ViewCount == Girdiler.Isaret);
        });

    public Task<int> HataylaAsync(string senaryo, Func<LabsDbContext, Task<int>> sorgu, params int[] numaralar)
        => SatirAsync(async db =>
        {
            int satir;
            try
            {
                satir = await sorgu(db);
            }
            catch (SqlException ex) when (ex.Errors.Cast<SqlError>().Any(e => numaralar.Contains(e.Number)))
            {
                _yakalananlar.Add((senaryo, ex.Errors.Cast<SqlError>().ToList()));
                return 0;
            }

            throw new InvalidOperationException(
                $"{senaryo}: SQL Server hatası ({string.Join(", ", numaralar)}) bekleniyordu, sorgu {satir} satırla döndü.");
        });

    public void HatalariYaz()
    {
        if (_yakalananlar.Count == 0)
            return;

        Console.WriteLine();
        Console.WriteLine("Yakalanan SQL Server hataları:");
        foreach (var (senaryo, hatalar) in _yakalananlar)
        {
            Console.WriteLine($"  · {senaryo}");
            foreach (var hata in hatalar)
                Console.WriteLine($"      {hata.Number}: {hata.Message}");
        }
    }
}
