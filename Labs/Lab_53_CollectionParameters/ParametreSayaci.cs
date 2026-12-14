using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Lab_53_CollectionParameters;

public sealed class ParametreSayaci : DbCommandInterceptor
{
    private readonly List<int> _parametreler = [];
    private bool _acik;

    public IReadOnlyList<int> Parametreler => _parametreler;

    public void Baslat()
    {
        _parametreler.Clear();
        _acik = true;
    }

    public void Durdur() => _acik = false;

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        if (_acik && command.CommandText.Contains(YaziContext.Tablo, StringComparison.Ordinal))
            _parametreler.Add(command.Parameters.Count);

        return ValueTask.FromResult(result);
    }
}
