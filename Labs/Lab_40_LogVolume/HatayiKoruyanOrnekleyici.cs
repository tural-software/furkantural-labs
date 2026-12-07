using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Lab_40_LogVolume;

public sealed class HatayiKoruyanOrnekleyici : LoggingSampler
{
    public override bool ShouldSample<TState>(in LogEntry<TState> logEntry)
        => logEntry.LogLevel >= LogLevel.Error || (Activity.Current?.Recorded ?? true);
}
