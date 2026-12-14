using Microsoft.EntityFrameworkCore.Query;
using Microsoft.EntityFrameworkCore.SqlServer.Infrastructure.Internal;
using Microsoft.EntityFrameworkCore.SqlServer.Query.Internal;
using Microsoft.EntityFrameworkCore.Storage;

namespace Lab_53_CollectionSqlCache;

public sealed class SayanSqlUreticiFabrikasi(
    QuerySqlGeneratorDependencies dependencies,
    IRelationalTypeMappingSource typeMappingSource,
    ISqlServerSingletonOptions sqlServerSingletonOptions)
    : SqlServerQuerySqlGeneratorFactory(dependencies, typeMappingSource, sqlServerSingletonOptions)
{
    private static int _sayi;

    public static int Sayi => Volatile.Read(ref _sayi);

    public static void Sifirla() => Interlocked.Exchange(ref _sayi, 0);

    public override QuerySqlGenerator Create()
    {
        Interlocked.Increment(ref _sayi);
        return base.Create();
    }
}
