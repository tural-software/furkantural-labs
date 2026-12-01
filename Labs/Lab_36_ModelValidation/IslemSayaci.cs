namespace Lab_36_ModelValidation;

public sealed class IslemSayaci
{
    private int _islenen;
    private int _gecersizModel;

    public int Islenen => Volatile.Read(ref _islenen);

    public int GecersizModel => Volatile.Read(ref _gecersizModel);

    public void Isle() => Interlocked.Increment(ref _islenen);

    public void GecersizModelGordu() => Interlocked.Increment(ref _gecersizModel);

    public void Sifirla()
    {
        Volatile.Write(ref _islenen, 0);
        Volatile.Write(ref _gecersizModel, 0);
    }
}
