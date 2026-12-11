using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Lab_47_RetryTransaction;

public enum Ariza
{
    IstekUlasmadan,
    CommitOncesi,
    CommitSonrasi
}

public sealed class ArizaPlani
{
    public Ariza Tur { get; private set; }
    public bool Tetiklendi { get; private set; }
    public int TamamlananCommit { get; private set; }

    public void Kur(Ariza tur) => (Tur, Tetiklendi, TamamlananCommit) = (tur, false, 0);

    public void CommitGoruldu() => TamamlananCommit++;

    public bool Tetikle(Ariza nokta)
    {
        if (Tur != nokta || Tetiklendi)
            return false;

        Tetiklendi = true;
        return true;
    }

    public static TimeoutException Hata() => new("Lab_47: bağlantı koptu (enjekte edilen geçici arıza).");
}

public sealed class KomutArizasi(ArizaPlani plan) : DbCommandInterceptor
{
    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        if (command.CommandText.Contains($"[{SiparisContext.Tablo}]", StringComparison.Ordinal)
            && command.CommandText.Contains("INSERT", StringComparison.Ordinal)
            && plan.Tetikle(Ariza.IstekUlasmadan))
            throw ArizaPlani.Hata();

        return ValueTask.FromResult(result);
    }
}

public sealed class CommitArizasi(ArizaPlani plan) : DbTransactionInterceptor
{
    public override ValueTask<InterceptionResult> TransactionCommittingAsync(
        DbTransaction transaction, TransactionEventData eventData, InterceptionResult result,
        CancellationToken cancellationToken = default)
    {
        if (plan.Tetikle(Ariza.CommitOncesi))
            throw ArizaPlani.Hata();

        return ValueTask.FromResult(result);
    }

    public override Task TransactionCommittedAsync(
        DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        plan.CommitGoruldu();
        if (plan.Tetikle(Ariza.CommitSonrasi))
            throw ArizaPlani.Hata();

        return Task.CompletedTask;
    }
}
