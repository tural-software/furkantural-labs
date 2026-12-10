using System.Data.Common;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Lab_46_QueryFilterIndex;

public static partial class OkumaSayaci
{
    public static async Task<(int Okuma, T Sonuc)> OlcAsync<T>(DbContext db, string tablo, Func<Task<T>> sorgu)
    {
        await db.Database.OpenConnectionAsync();
        try
        {
            await db.Database.ExecuteSqlRawAsync("SET LANGUAGE us_english; SET STATISTICS IO ON;");

            var baglanti = (SqlConnection)db.Database.GetDbConnection();
            var okuma = 0;
            var satirSayisi = 0;

            void Dinle(object _, SqlInfoMessageEventArgs e)
            {
                foreach (SqlError ileti in e.Errors)
                {
                    foreach (Match eslesme in IstatistikSatiri().Matches(ileti.Message))
                    {
                        if (eslesme.Groups["tablo"].Value != tablo) continue;
                        okuma += int.Parse(eslesme.Groups["okuma"].Value);
                        satirSayisi++;
                    }
                }
            }

            baglanti.InfoMessage += Dinle;
            T sonuc;
            try
            {
                sonuc = await sorgu();
            }
            finally
            {
                baglanti.InfoMessage -= Dinle;
                await db.Database.ExecuteSqlRawAsync("SET STATISTICS IO OFF;");
            }

            if (satirSayisi != 1)
                throw new InvalidOperationException(
                    $"'{tablo}' için tek bir STATISTICS IO satırı bekleniyordu, {satirSayisi} geldi.");

            return (okuma, sonuc);
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    [GeneratedRegex(@"Table '(?<tablo>[^']+)'\. Scan count \d+, logical reads (?<okuma>\d+)")]
    private static partial Regex IstatistikSatiri();
}

public sealed class SonucBosaltici : DbCommandInterceptor
{
    public override InterceptionResult DataReaderClosing(
        DbCommand command, DataReaderClosingEventData eventData, InterceptionResult result)
    {
        while (eventData.DataReader.NextResult()) { }
        return result;
    }

    public override async ValueTask<InterceptionResult> DataReaderClosingAsync(
        DbCommand command, DataReaderClosingEventData eventData, InterceptionResult result)
    {
        while (await eventData.DataReader.NextResultAsync()) { }
        return result;
    }
}
