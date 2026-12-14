using System.Data.Common;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Lab_54_UpdateColumns;

public sealed partial class UpdateYakalayici : DbCommandInterceptor
{
    private static readonly List<string> Yakalanan = [];

    public static IReadOnlyList<string> Komutlar => Yakalanan;

    public static void Sifirla() => Yakalanan.Clear();

    public static int SetSutunlari(string sql)
    {
        var set = SetBolumu().Match(sql);
        if (!set.Success)
            throw new InvalidOperationException($"UPDATE komutunda SET bölümü bulunamadı:\n{sql}");

        return Atama().Matches(set.Groups["set"].Value).Count;
    }

    public override InterceptionResult<DbDataReader> ReaderExecuting(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
    {
        Yakala(command);
        return result;
    }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        Yakala(command);
        return ValueTask.FromResult(result);
    }

    public override InterceptionResult<int> NonQueryExecuting(
        DbCommand command, CommandEventData eventData, InterceptionResult<int> result)
    {
        Yakala(command);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Yakala(command);
        return ValueTask.FromResult(result);
    }

    private static void Yakala(DbCommand command)
    {
        if (command.CommandText.Contains($"UPDATE [{YaziContext.Tablo}]", StringComparison.Ordinal))
            Yakalanan.Add(command.CommandText);
    }

    [GeneratedRegex(@"UPDATE \[[^\]]+\] SET (?<set>.*?)\s*(OUTPUT|WHERE)", RegexOptions.Singleline)]
    private static partial Regex SetBolumu();

    [GeneratedRegex(@"\[[^\]]+\] = @")]
    private static partial Regex Atama();
}

public sealed class DamgaInterceptor : SaveChangesInterceptor
{
    public static readonly DateTime An = new(2026, 12, 14, 12, 0, 0, DateTimeKind.Utc);

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Damgala(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Damgala(eventData.Context);
        return ValueTask.FromResult(result);
    }

    private static void Damgala(DbContext? context)
    {
        if (context is null)
            return;

        foreach (var entry in context.ChangeTracker.Entries<Yazi>())
        {
            if (entry.State == EntityState.Modified)
                entry.Entity.UpdatedAt = An;
        }
    }
}
