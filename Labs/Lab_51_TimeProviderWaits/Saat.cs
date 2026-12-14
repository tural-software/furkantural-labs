namespace Lab_51_TimeProviderWaits;

internal interface ISaat
{
    DateTime UtcNow { get; }
}

internal sealed class SahteSaat(DateTime baslangic) : ISaat
{
    private DateTime _simdi = baslangic;

    public DateTime UtcNow => _simdi;

    public void IleriAl(TimeSpan sure) => _simdi += sure;
}
