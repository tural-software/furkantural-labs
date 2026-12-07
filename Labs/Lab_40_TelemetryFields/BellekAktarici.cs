using System.Diagnostics;
using System.Globalization;
using OpenTelemetry;
using OpenTelemetry.Logs;

namespace Lab_40_TelemetryFields;

public sealed record AktarilanKayit(
    string Kategori, string? OlayAdi, ActivityTraceId IzKimligi, IReadOnlyDictionary<string, string?> Alanlar);

public sealed class BellekAktarici(string kategori) : BaseExporter<LogRecord>
{
    private readonly List<AktarilanKayit> _kayitlar = [];
    private readonly Lock _kilit = new();

    public IReadOnlyList<AktarilanKayit> Kayitlar
    {
        get { lock (_kilit) return [.. _kayitlar]; }
    }

    public void Temizle()
    {
        lock (_kilit) _kayitlar.Clear();
    }

    public override ExportResult Export(in Batch<LogRecord> batch)
    {
        foreach (var kayit in batch)
        {
            if (kayit.CategoryName != kategori)
                continue;

            var alanlar = new Dictionary<string, string?>(StringComparer.Ordinal);
            foreach (var alan in kayit.Attributes ?? [])
                alanlar[alan.Key] = Convert.ToString(alan.Value, CultureInfo.InvariantCulture);

            lock (_kilit)
                _kayitlar.Add(new AktarilanKayit(kayit.CategoryName, kayit.EventId.Name, kayit.TraceId, alanlar));
        }

        return ExportResult.Success;
    }
}
