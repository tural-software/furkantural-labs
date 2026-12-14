using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Lab_52_SaveChangesBatches;

public sealed class KomutSayaci : DbCommandInterceptor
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
        Kaydet(command);
        return ValueTask.FromResult(result);
    }

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Kaydet(command);
        return ValueTask.FromResult(result);
    }

    public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<object> result,
        CancellationToken cancellationToken = default)
    {
        Kaydet(command);
        return ValueTask.FromResult(result);
    }

    private void Kaydet(DbCommand command)
    {
        if (_acik && command.CommandText.Contains(SiparisContext.Onek, StringComparison.Ordinal))
            _parametreler.Add(command.Parameters.Count);
    }
}
