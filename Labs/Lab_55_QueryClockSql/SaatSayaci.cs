using System.Data.Common;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Lab_55_QueryClockSql;

public sealed partial class SaatSayaci : DbCommandInterceptor
{
    private static readonly List<string> Yakalanan = [];

    public static IReadOnlyList<string> Komutlar => Yakalanan;

    public static void Sifirla() => Yakalanan.Clear();

    public static int Cagri() => Yakalanan.Sum(k => SaatFonksiyonu().Matches(k).Count);

    public static IReadOnlyList<string> Fonksiyonlar()
        => [.. Yakalanan.SelectMany(k => SaatFonksiyonu().Matches(k).Select(m => m.Groups["ad"].Value))];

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

    public override InterceptionResult<object> ScalarExecuting(
        DbCommand command, CommandEventData eventData, InterceptionResult<object> result)
    {
        Yakala(command);
        return result;
    }

    public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<object> result,
        CancellationToken cancellationToken = default)
    {
        Yakala(command);
        return ValueTask.FromResult(result);
    }

    private static void Yakala(DbCommand command)
    {
        if (OlayContext.Tablolar.Any(t => command.CommandText.Contains($"[{t}]", StringComparison.Ordinal)))
            Yakalanan.Add(command.CommandText);
    }

    [GeneratedRegex(@"\b(?<ad>GETUTCDATE|GETDATE|SYSUTCDATETIME|SYSDATETIMEOFFSET|SYSDATETIME)\(\)")]
    private static partial Regex SaatFonksiyonu();
}
