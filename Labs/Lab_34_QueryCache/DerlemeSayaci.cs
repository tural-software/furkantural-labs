using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Lab_34_QueryCache;

public sealed class DerlemeSayaci : IQueryExpressionInterceptor
{
    private int _sayi;

    public int Sayi => Volatile.Read(ref _sayi);

    public Expression QueryCompilationStarting(Expression queryExpression, QueryExpressionEventData eventData)
    {
        Interlocked.Increment(ref _sayi);
        return queryExpression;
    }
}
