using System.Diagnostics;
using AskPearlsCS_DAL.DBContext;
using AskPearlsCS_DAL.DBModels;
using Microsoft.EntityFrameworkCore;

namespace AskPearlsCS_DAL.app_Repository;

public sealed class DatabaseStartupProbe(DBContextModel db)
{
    public async Task WarmUpAsync(CancellationToken ct)
    {
        var timer = Stopwatch.StartNew();
        Console.WriteLine("DB WARMUP: Building EF model...");
        var count = db.Model.GetEntityTypes().Count();
        Console.WriteLine($"DB WARMUP: {count} entities; {timer.ElapsedMilliseconds} ms");
        timer.Restart();
        var connection = db.Database.GetDbConnection();
        Console.WriteLine($"DB WARMUP: Opening {connection.DataSource} / {connection.Database}");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        await db.Database.OpenConnectionAsync(timeout.Token);
        try
        {
            Console.WriteLine($"DB WARMUP: Connected in {timer.ElapsedMilliseconds} ms");
            timer.Restart();
            _ = await db.Set<AskpearlsPortalUserSubscriptionBillingWebhookEventList>()
                .AsNoTracking().AnyAsync(timeout.Token);
            Console.WriteLine($"DB WARMUP: Webhook table readable in {timer.ElapsedMilliseconds} ms");
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
        Console.WriteLine("DB WARMUP: READY");
    }
}
