using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Lab_47_RetryOnFailure;

public enum Ariza
{
    Yok,
    IstekUlasmadan,
    YanitKayboldu
}

public sealed class ArizaPlani
{
    public Ariza Tur { get; private set; }
    public bool Tetiklendi { get; private set; }
    public int SiparisEkleme { get; private set; }
    public int SiparisSorgusu { get; private set; }
    public int BaslayanTransaction { get; private set; }

    public void Kur(Ariza tur)
        => (Tur, Tetiklendi, SiparisEkleme, SiparisSorgusu, BaslayanTransaction) = (tur, false, 0, 0, 0);

    public void EklemeGoruldu() => SiparisEkleme++;

    public void SorguGoruldu() => SiparisSorgusu++;

    public void TransactionGoruldu() => BaslayanTransaction++;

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
        if (SiparisEklemesi(command))
        {
            plan.EklemeGoruldu();
            if (plan.Tetikle(Ariza.IstekUlasmadan))
                throw ArizaPlani.Hata();
        }
        else if (SiparisTablosu(command) && command.CommandText.Contains("SELECT", StringComparison.Ordinal))
        {
            plan.SorguGoruldu();
        }

        return ValueTask.FromResult(result);
    }

    public override async ValueTask<DbDataReader> ReaderExecutedAsync(
        DbCommand command, CommandExecutedEventData eventData, DbDataReader result,
        CancellationToken cancellationToken = default)
    {
        if (SiparisEklemesi(command) && plan.Tetikle(Ariza.YanitKayboldu))
        {
            await result.DisposeAsync();
            throw ArizaPlani.Hata();
        }

        return result;
    }

    private static bool SiparisEklemesi(DbCommand command)
        => SiparisTablosu(command) && command.CommandText.Contains("INSERT", StringComparison.Ordinal);

    private static bool SiparisTablosu(DbCommand command)
        => command.CommandText.Contains($"[{SiparisContext.SiparisTablo}]", StringComparison.Ordinal);
}

public sealed class TransactionSayaci(ArizaPlani plan) : DbTransactionInterceptor
{
    public override ValueTask<DbTransaction> TransactionStartedAsync(
        DbConnection connection, TransactionEndEventData eventData, DbTransaction result,
        CancellationToken cancellationToken = default)
    {
        plan.TransactionGoruldu();
        return ValueTask.FromResult(result);
    }
}
