using Microsoft.Extensions.Logging;

namespace Lab_40_LoggerMessageCost;

public sealed class SayanSaglayici : ILoggerProvider
{
    public int Ulasan { get; set; }

    public ILogger CreateLogger(string categoryName) => new SayanKaydedici(this);

    public void Dispose() { }

    private sealed class SayanKaydedici(SayanSaglayici saglayici) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
            => saglayici.Ulasan++;
    }
}
