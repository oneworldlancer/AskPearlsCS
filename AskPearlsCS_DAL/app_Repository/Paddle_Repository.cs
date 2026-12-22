using AskPearlsCS_DAL.DBContext;
using AskPearlsCS_DAL.DBModels;

using AskPearlsCS_DOMAIN.app_ContractsManager;

using Microsoft.EntityFrameworkCore;

using System.Data;
namespace AskPearlsCS_DAL.app_Repository;

public interface IPaddle_Repository
{
    Task<string?> PriceAsync(string environment, string plan, string interval, CancellationToken ct);
    Task ReserveAsync(Guid id, string environment, string owner, string price, CancellationToken ct);
    Task AttachAsync(Guid id, string transaction, CancellationToken ct);
    Task StoreAsync(string environment, PaddleEvent evt, CancellationToken ct);
}
public sealed class Paddle_Repository(DBContextModel db) : IPaddle_Repository
{
    private IQueryable<AskpearlsPortalApplicationSubscriptionPlanPriceList> Prices(string environment) =>
        from p in db.Set<AskpearlsPortalApplicationSubscriptionPlanPriceList>()
        join plan in db.Set<AskpearlsPortalApplicationSubscriptionPlanList>() on p.SubscriptionPlanTokenId equals plan.SubscriptionPlanTokenId
        join provider in db.Set<AskpearlsPortalApplicationSubscriptionPlanProviderList>() on p.SubscriptionPlanProviderTokenId equals provider.SubscriptionPlanProviderTokenId
        where p.AccountType == "portal" && plan.AccountType == "portal" && provider.AccountType == "portal"
          && p.IsActive == true && p.IsVisible == true && p.IsCheckoutEnabled == true
          && plan.IsActive == true && plan.IsVisible == true && plan.IsCheckoutEnabled == true
          && provider.IsActive == true && provider.IsVisible == true && provider.IsCheckoutEnabled == true
          && provider.SubscriptionPlanTokenId == plan.SubscriptionPlanTokenId
          && provider.PaymentProviderCode == "paddle" && provider.PaymentEnvironment == environment
          && p.SubscriptionPlanBillingPaymentCode == "paddle" && p.SubscriptionPlanBillingPaymentEnvironment == environment
          && p.SubscriptionPlanBillingProviderProductTokenId == provider.ProviderProductTokenId
          && p.SubscriptionPlanPriceAmountMinor > 0 && p.SubscriptionPlanBillingIntervalFrequency == 1
        select p;
    public async Task<string?> PriceAsync(string environment, string plan, string interval, CancellationToken ct)
    {
        var rows = await (from p in Prices(environment)
                          join s in db.Set<AskpearlsPortalApplicationSubscriptionPlanList>() on p.SubscriptionPlanTokenId equals s.SubscriptionPlanTokenId
                          where s.SubscriptionPlanCode == plan && p.SubscriptionPlanBillingIntervalCode == interval
                          select p.SubscriptionPlanBillingProviderPriceTokenId).Take(2).ToListAsync(ct);
        return rows.Count == 1 ? rows[0] : null;
    }
    public async Task ReserveAsync(Guid id, string environment, string owner, string price, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var p = await Prices(environment).SingleAsync(x => x.SubscriptionPlanBillingProviderPriceTokenId == price, ct);
        var now = DateTime.UtcNow;
        var checkouts = db.Set<AskpearlsPortalUserSubscriptionBillingCheckoutList>();
        if (await checkouts.AnyAsync(x => x.OwnerUserTokenId == owner && x.PaymentProviderCode == "paddle" && x.PaymentEnvironment == environment && (x.BillingCheckoutStatusCode == "created" || x.BillingCheckoutStatusCode == "pending" || x.BillingCheckoutStatusCode == "upgrade_pending" || x.BillingCheckoutStatusCode == "downgrade_pending"), ct)) throw new InvalidOperationException("An existing checkout requires reconciliation.");
        if (await db.Set<AskpearlsPortalUserSubscriptionBillingProviderList>().AnyAsync(x => x.OwnerUserTokenId == owner && x.PaymentProviderCode == "paddle" && x.PaymentEnvironment == environment && x.BillingProviderSubscriptionStatusCode != "canceled", ct)) throw new InvalidOperationException("Manage the existing subscription instead.");
        checkouts.Add(new() { RowViewTokenId = Guid.NewGuid(), AccountType = "portal", OwnerUserTokenId = owner, BillingCheckoutTokenId = id.ToString("D"), SubscriptionPlanTokenId = p.SubscriptionPlanTokenId, SubscriptionPlanProviderTokenId = p.SubscriptionPlanProviderTokenId, SubscriptionPlanPriceTokenId = p.SubscriptionPlanPriceTokenId, ProviderPriceId = price, ProviderProductId = p.SubscriptionPlanBillingProviderProductTokenId, PaymentProviderCode = "paddle", PaymentEnvironment = environment, BillingPeriodCode = p.SubscriptionPlanBillingIntervalCode, CurrencyCode = p.CurrencyCode, ExpectedAmountMinor = p.SubscriptionPlanPriceAmountMinor, BillingCheckoutStatusCode = "created", CreatedUtc = now, CreatedDate = now, UpdatedDate = now, ExpiresUtc = now.AddHours(1), IsActive = true, IsVisible = true });
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }
    public async Task AttachAsync(Guid id, string transaction, CancellationToken ct)
    {
        var key = id.ToString("D");
        var row = await db.Set<AskpearlsPortalUserSubscriptionBillingCheckoutList>().SingleAsync(x => x.BillingCheckoutTokenId == key && x.PaymentProviderCode == "paddle", ct);
        row.ProviderTransactionTokenId = transaction; row.BillingCheckoutStatusCode = "pending"; row.UpdatedDate = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
    }
    public async Task StoreAsync(string environment, PaddleEvent evt, CancellationToken ct)
    {
        const int maxAttempts = 4;
        for (var attempt = 1; ; attempt++)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                await StoreOnceAsync(environment, evt, ct);
                return;
            }
            catch (Exception ex) when (
                attempt < maxAttempts && IsDeadlock(ex) && !ct.IsCancellationRequested)
            {
                // StoreOnceAsync has disposed its failed transaction. SQL Server
                // rolled back the deadlock victim; discard failed tracked inserts
                // and rerun the duplicate check in a fresh transaction.
                db.ChangeTracker.Clear();
                var delayMs = 100 * (1 << (attempt - 1)) + Random.Shared.Next(25, 126);
                Console.WriteLine($"Paddle webhook SQL deadlock; retry {attempt + 1}/{maxAttempts} after {delayMs} ms.");
                await Task.Delay(delayMs, ct);
            }
        }
    }

    private static bool IsDeadlock(Exception ex)
    {
        for (Exception? current = ex; current != null; current = current.InnerException)
        {
            if (current is Microsoft.Data.SqlClient.SqlException sql)
            {
                foreach (Microsoft.Data.SqlClient.SqlError error in sql.Errors)
                    if (error.Number == 1205) return true;
            }
        }
        return false;
    }

    private async Task StoreOnceAsync(string environment, PaddleEvent evt, CancellationToken ct)
    {
        var isPlatformEvent = !string.IsNullOrWhiteSpace(evt.EventId)
            && evt.EventId.StartsWith("evt_", StringComparison.Ordinal);

        var isSimulationEvent = environment == "Sandbox"
            && !string.IsNullOrWhiteSpace(evt.EventId)
            && evt.EventId.StartsWith("ntfsimevt_", StringComparison.Ordinal);

        if ((!isPlatformEvent && !isSimulationEvent)
            || string.IsNullOrWhiteSpace(evt.EventType))
        {
            throw new System.Text.Json.JsonException("Invalid Paddle event.");
        }

        var timer = System.Diagnostics.Stopwatch.StartNew();
        var stage = "Initializing database storage";
        Console.WriteLine("========================================");
        Console.WriteLine("PADDLE DATABASE STORAGE STARTED");
        Console.WriteLine($"Event ID: {evt.EventId}");
        Console.WriteLine($"Cancellation requested: {ct.IsCancellationRequested}");

        try
        {
            Console.WriteLine($"Database provider: {db.Database.ProviderName}");
            Console.WriteLine($"Database name: {db.Database.GetDbConnection().Database}");
            Console.WriteLine($"Connection state: {db.Database.GetDbConnection().State}");

            stage = "Starting SQL transaction";
            Console.WriteLine($"{stage}...");
            ct.ThrowIfCancellationRequested();

            await using var tx = await db.Database.BeginTransactionAsync(
                IsolationLevel.Serializable, ct);

            Console.WriteLine($"SUCCESS: SQL transaction started ({timer.ElapsedMilliseconds} ms).");

            stage = "Checking duplicate webhook event";
            Console.WriteLine($"{stage}...");
            var rows = db.Set<AskpearlsPortalUserSubscriptionBillingWebhookEventList>();
            var exists = await rows.AnyAsync(x =>
                x.PaymentProviderCode == "paddle"
                && x.WebhookEventEnvironment == environment
                && x.ProviderEventTokenId == evt.EventId, ct);

            if (!exists)
            {
                stage = "Saving webhook event";
                Console.WriteLine($"{stage}...");
                rows.Add(new()
                {
                    RowViewTokenId = Guid.NewGuid(),
                    AccountType = "portal",
                    WebhookEventTokenId = Guid.NewGuid().ToString("D"),
                    PaymentProviderCode = "paddle",
                    WebhookEventEnvironment = environment,
                    ProviderEventTokenId = evt.EventId,
                    WebhookEventType = evt.EventType,
                    WebhookEventPayload = evt.Payload,
                    OccurredUtc = evt.OccurredUtc,
                    ReceivedUtc = DateTime.UtcNow,
                    ProcessingStatusCode = "pending",
                    ProcessingAttempts = 0,
                    IsActive = true,
                    IsVisible = true
                });
                await db.SaveChangesAsync(ct);
                Console.WriteLine("SUCCESS: Webhook event saved (awaiting commit).");
            }
            else
            {
                Console.WriteLine("Duplicate event found; insertion skipped.");
            }

            stage = "Committing SQL transaction";
            Console.WriteLine($"{stage}...");
            await tx.CommitAsync(ct);
            Console.WriteLine("SUCCESS: SQL transaction committed.");
        }
        catch (OperationCanceledException ex)
        {
            Console.WriteLine($"CANCELED at: {stage}");
            Console.WriteLine($"Cancellation requested: {ct.IsCancellationRequested}");
            Console.WriteLine($"Exception type: {ex.GetType().FullName}");
            throw;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"FAILED at: {stage}");
            Console.WriteLine($"Exception type: {ex.GetType().FullName}");
            Console.WriteLine($"Inner exception type: {ex.InnerException?.GetType().FullName}");
            // Preserve the original exception for the API's exception logging.
            throw;
        }
        finally
        {
            Console.WriteLine($"Total database elapsed: {timer.ElapsedMilliseconds} ms");
            Console.WriteLine("========================================");
        }
    }
}

