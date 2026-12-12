using System.Data.Common;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Lab_48_DefaultValueSentinel;

public sealed partial class KomutKaydi : DbCommandInterceptor
{
    private readonly List<string> _komutlar = [];

    public void Temizle() => _komutlar.Clear();

    public IReadOnlyList<IReadOnlySet<string>> EklenenSutunlar()
        => _komutlar
            .SelectMany(k => InsertSutunlari().Matches(k))
            .Select(m => (IReadOnlySet<string>)m.Groups[1].Value
                .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Select(s => s.Trim('[', ']'))
                .ToHashSet(StringComparer.Ordinal))
            .ToList();

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        if (command.CommandText.Contains(YaziContext.Tablo, StringComparison.Ordinal))
            _komutlar.Add(command.CommandText);

        return ValueTask.FromResult(result);
    }

    [GeneratedRegex(@"INSERT\s+(?:INTO\s+\[[^\]]+\]\s*)?\(([^)]*)\)")]
    private static partial Regex InsertSutunlari();
}
