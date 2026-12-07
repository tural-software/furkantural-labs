using OpenTelemetry;
using OpenTelemetry.Logs;

namespace Lab_40_LogVolume;

public sealed class SayanAktarici(string kategori) : BaseExporter<LogRecord>
{
    private int _sayi;

    public int Sayi => Volatile.Read(ref _sayi);

    public override ExportResult Export(in Batch<LogRecord> batch)
    {
        foreach (var kayit in batch)
            if (kayit.CategoryName == kategori)
                Interlocked.Increment(ref _sayi);

        return ExportResult.Success;
    }
}
