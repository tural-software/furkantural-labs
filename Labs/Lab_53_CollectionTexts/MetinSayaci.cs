using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Lab_53_CollectionTexts;

public sealed class MetinSayaci : DbCommandInterceptor
{
    private readonly HashSet<string> _metinler = new(StringComparer.Ordinal);
    private bool _acik;

    public int FarkliMetin => _metinler.Count;

    public void Baslat()
    {
        _metinler.Clear();
        _acik = true;
    }

    public void Durdur() => _acik = false;

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        if (_acik && command.CommandText.Contains(YaziContext.Tablo, StringComparison.Ordinal))
            _metinler.Add(command.CommandText);

        return ValueTask.FromResult(result);
    }
}
