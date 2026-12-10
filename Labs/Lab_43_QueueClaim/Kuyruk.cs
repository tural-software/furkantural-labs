using Microsoft.EntityFrameworkCore;

namespace Lab_43_QueueClaim;

public sealed class Is
{
    public int Id { get; set; }
    public byte Durum { get; set; }
}

public static class Durumlar
{
    public const byte Bekliyor = 0;
    public const byte Isleniyor = 1;
    public const byte Bitti = 2;
}

public sealed class KuyrukContext(DbContextOptions<KuyrukContext> options) : DbContext(options)
{
    public const string Tablo = "Lab43_Sahiplenme";

    public const string OlusturSql = $"""
        IF OBJECT_ID(N'dbo.{Tablo}') IS NOT NULL DROP TABLE dbo.{Tablo};
        CREATE TABLE dbo.{Tablo} (
            Id    int     IDENTITY(1,1) NOT NULL PRIMARY KEY,
            Durum tinyint NOT NULL
        );
        CREATE INDEX IX_{Tablo}_Durum_Id ON dbo.{Tablo} (Durum, Id);
        """;

    public const string KaldirSql = $"IF OBJECT_ID(N'dbo.{Tablo}') IS NOT NULL DROP TABLE dbo.{Tablo};";

    public const string KilitliOkuSql = $"""
        SELECT TOP (1) Id AS Value
        FROM dbo.{Tablo} WITH (UPDLOCK, READPAST, ROWLOCK)
        WHERE Durum = 0
        ORDER BY Id
        """;

    public const string TekCumledeSahiplenSql = $"""
        WITH Siradaki AS (
            SELECT TOP (1) Id, Durum
            FROM dbo.{Tablo} WITH (UPDLOCK, READPAST, ROWLOCK)
            WHERE Durum = 0
            ORDER BY Id
        )
        UPDATE Siradaki SET Durum = 1
        OUTPUT inserted.Id AS Value;
        """;

    public DbSet<Is> Isler => Set<Is>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
        => modelBuilder.Entity<Is>(b =>
        {
            b.ToTable(Tablo);
            b.HasKey(x => x.Id);
        });
}

public sealed class Engel(int katilimci)
{
    private readonly object _kilit = new();
    private int _kalan = katilimci;
    private int _bekleyen;
    private TaskCompletionSource _tur = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public int Acilis { get; private set; }

    public Task BekleAsync()
    {
        lock (_kilit)
        {
            var tur = _tur.Task;
            if (++_bekleyen == _kalan)
                Ac();
            return tur;
        }
    }

    public void Ayril()
    {
        lock (_kilit)
        {
            _kalan--;
            if (_kalan > 0 && _bekleyen == _kalan)
                Ac();
        }
    }

    private void Ac()
    {
        var tur = _tur;
        _tur = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _bekleyen = 0;
        Acilis++;
        tur.SetResult();
    }
}
