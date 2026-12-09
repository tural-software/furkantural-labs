using System.Diagnostics;
using OpenTelemetry;
using OpenTelemetry.Logs;

namespace Lab_41_BatchTracing;

public sealed record AktarilanSpan(string Kaynak, string Ad, ActivityTraceId Iz, IReadOnlyList<ActivityTraceId> Baglantilar);

public sealed record AktarilanKayit(string Kategori, string? OlayAdi, ActivityTraceId Iz);

public sealed class SpanAktarici : BaseExporter<Activity>
{
    private readonly List<AktarilanSpan> _spanlar = [];
    private readonly Lock _kilit = new();

    public IReadOnlyList<AktarilanSpan> Spanlar
    {
        get { lock (_kilit) return [.. _spanlar]; }
    }

    public override ExportResult Export(in Batch<Activity> batch)
    {
        foreach (var etkinlik in batch)
        {
            var span = new AktarilanSpan(
                etkinlik.Source.Name, etkinlik.DisplayName, etkinlik.TraceId, [.. etkinlik.Links.Select(b => b.Context.TraceId)]);
            lock (_kilit)
                _spanlar.Add(span);
        }

        return ExportResult.Success;
    }
}

public sealed class KayitAktarici(string kategori) : BaseExporter<LogRecord>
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
            if (kayit.CategoryName != kategori)
                continue;

            lock (_kilit)
                _kayitlar.Add(new AktarilanKayit(kategori, kayit.EventId.Name, kayit.TraceId));
        }

        return ExportResult.Success;
    }
}
