using System.Globalization;
using Microsoft.Extensions.Logging;

namespace Lab_41_GeneratorCost;

public sealed class SayanSaglayici : ILoggerProvider
{
    public int Ulasan { get; set; }

    public Type? SonDurumTuru { get; set; }

    public bool DegerleriOku { get; set; }

    public string? SonOkunanEposta { get; set; }

    public ILogger CreateLogger(string categoryName) => new SayanKaydedici(this);

    public void Dispose() { }

    private sealed class SayanKaydedici(SayanSaglayici saglayici) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            saglayici.Ulasan++;
            saglayici.SonDurumTuru = typeof(TState);

            if (!saglayici.DegerleriOku || state is not IReadOnlyList<KeyValuePair<string, object?>> alanlar)
                return;

            for (var i = 0; i < alanlar.Count; i++)
            {
                var deger = Convert.ToString(alanlar[i].Value, CultureInfo.InvariantCulture);
                if (alanlar[i].Key == SiparisKayitlari.EpostaEtiketi)
                    saglayici.SonOkunanEposta = deger;
            }
        }
    }
}
