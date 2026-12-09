using System.Diagnostics;
using System.Globalization;
using OpenTelemetry;
using OpenTelemetry.Logs;

namespace Lab_41_RequestBuffer;

public sealed record AktarilanKayit(
    string Kategori, string? OlayAdi, int? SiparisNo, ActivityTraceId Iz, ActivitySpanId Span, DateTime Zaman);

public sealed class BellekAktarici(string onEk) : BaseExporter<LogRecord>
{
    private readonly List<AktarilanKayit> _kayitlar = [];
    private readonly Lock _kilit = new();

    public IReadOnlyList<AktarilanKayit> Kayitlar
    {
        get { lock (_kilit) return [.. _kayitlar]; }
    }

    public override ExportResult Export(in Batch<LogRecord> batch)
    {
        foreach (var kayit in batch)
        {
            if (kayit.CategoryName is not { } kategori || !kategori.StartsWith(onEk, StringComparison.Ordinal))
                continue;

            int? siparisNo = null;
            foreach (var alan in kayit.Attributes ?? [])
                if (string.Equals(alan.Key, "siparisNo", StringComparison.OrdinalIgnoreCase)
                    && int.TryParse(Convert.ToString(alan.Value, CultureInfo.InvariantCulture), CultureInfo.InvariantCulture, out var no))
                    siparisNo = no;

            lock (_kilit)
                _kayitlar.Add(new AktarilanKayit(kategori, kayit.EventId.Name, siparisNo, kayit.TraceId, kayit.SpanId, kayit.Timestamp));
        }

        return ExportResult.Success;
    }
}
