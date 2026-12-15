namespace Lab_58_ImmutableEntries;

public enum Sira
{
    UstUsteBinmeden,
    IkiDenemeUstUste,
    SupurmeGirdiAlindiktanSonra,
    DenemeKarardanSonra,
    GirisVeDenemeKarardanSonra
}

public enum YazanDurumu
{
    Bitti,
    KilitteBekliyor
}

public sealed class Kesit
{
    private Action? _girdiAlindi;
    private Action? _kararVerildi;

    public void GirdiAlindiginda(Action islem) => _girdiAlindi = islem;

    public void KararVerildiginde(Action islem) => _kararVerildi = islem;

    public void GirdiAlindi() => Interlocked.Exchange(ref _girdiAlindi, null)?.Invoke();

    public void KararVerildi() => Interlocked.Exchange(ref _kararVerildi, null)?.Invoke();

    public bool Bekleyen => Volatile.Read(ref _girdiAlindi) is not null || Volatile.Read(ref _kararVerildi) is not null;
}

public sealed class Yazan
{
    private static readonly TimeSpan Sinir = TimeSpan.FromSeconds(5);

    private readonly ManualResetEventSlim _girdiAlindi = new();
    private readonly Thread _thread;
    private volatile bool _bitti;
    private Exception? _hata;

    private Yazan(Action islem)
    {
        _thread = new Thread(() =>
        {
            try
            {
                islem();
            }
            catch (Exception ex)
            {
                _hata = ex;
            }
            finally
            {
                _bitti = true;
            }
        })
        {
            IsBackground = true
        };
    }

    public static Yazan Baslat(Kesit kesit, Action islem)
    {
        var yazan = new Yazan(islem);
        kesit.GirdiAlindiginda(yazan._girdiAlindi.Set);
        yazan._thread.Start();
        return yazan;
    }

    public YazanDurumu BitenceYaDaKilitteBekleyince()
    {
        if (!_girdiAlindi.Wait(Sinir))
            throw new InvalidOperationException("Yazan iş parçacığı girdiyi sözlükten almadı.");

        var sure = System.Diagnostics.Stopwatch.StartNew();
        while (true)
        {
            if (_bitti)
                return YazanDurumu.Bitti;

            if ((_thread.ThreadState & ThreadState.WaitSleepJoin) != 0)
                return YazanDurumu.KilitteBekliyor;

            if (sure.Elapsed > Sinir)
                throw new InvalidOperationException("Yazan iş parçacığı ne bitti ne de kilitte bekledi.");

            Thread.Yield();
        }
    }

    public void Bitir()
    {
        if (!_thread.Join(Sinir))
            throw new InvalidOperationException("Yazan iş parçacığı bitmedi.");

        if (_hata is not null)
            throw new InvalidOperationException("Yazan iş parçacığı hata verdi.", _hata);
    }
}
