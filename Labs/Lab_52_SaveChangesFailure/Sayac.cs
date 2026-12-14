using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Lab_52_SaveChangesFailure;

public sealed class KomutSayaci : DbCommandInterceptor
{
    private bool _acik;

    public int Komut { get; private set; }

    public void Baslat()
    {
        Komut = 0;
        _acik = true;
    }

    public void Durdur() => _acik = false;

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        if (_acik && command.CommandText.Contains(KayitContext.Tablo, StringComparison.Ordinal))
            Komut++;

        return ValueTask.FromResult(result);
    }
}

public sealed class TransactionSayaci : DbTransactionInterceptor
{
    private bool _acik;

    public int Transaction { get; private set; }

    public void Baslat()
    {
        Transaction = 0;
        _acik = true;
    }

    public void Durdur() => _acik = false;

    public override ValueTask<DbTransaction> TransactionStartedAsync(
        DbConnection connection, TransactionEndEventData eventData, DbTransaction result,
        CancellationToken cancellationToken = default)
    {
        if (_acik)
            Transaction++;

        return ValueTask.FromResult(result);
    }
}
