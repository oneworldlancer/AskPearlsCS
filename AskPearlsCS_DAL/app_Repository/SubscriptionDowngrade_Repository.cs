using System.Data;
using AskPearlsCS_DAL.DBContext;
using AskPearlsCS_DAL.DBModels;
using AskPearlsCS_DOMAIN.app_ContractsManager;
using Microsoft.EntityFrameworkCore;

namespace AskPearlsCS_DAL.app_Repository;

public sealed class SubscriptionDowngrade_Repository(DBContextModel db)
{
    public sealed record Mapping(string Owner, string LocalSubscription, string Subscription, string Customer,
        string CurrentPlan, string TargetPlan, string CurrentPrice, string TargetPrice,
        string Currency, DateTimeOffset PeriodEnd, long TargetMinor, IReadOnlyList<DowngradeResource> Resources);
    private IQueryable<AskpearlsPortalUserSubscriptionBillingProviderList> Providers =>
        db.Set<AskpearlsPortalUserSubscriptionBillingProviderList>().AsNoTracking().Where(x =>
            x.AccountType == "portal" && x.PaymentProviderCode == "paddle" && x.PaymentEnvironment == "Sandbox");
    private IQueryable<AskpearlsPortalUserSubscriptionBillingCheckoutList> Requests =>
        db.Set<AskpearlsPortalUserSubscriptionBillingCheckoutList>().Where(x =>
            x.AccountType == "portal" && x.PaymentProviderCode == "paddle" && x.PaymentEnvironment == "Sandbox");
    private IQueryable<AskpearlsPortalApplicationSubscriptionPlanPriceList> Prices =>
        from p in db.Set<AskpearlsPortalApplicationSubscriptionPlanPriceList>().AsNoTracking()
        join plan in db.Set<AskpearlsPortalApplicationSubscriptionPlanList>().AsNoTracking()
            on p.SubscriptionPlanTokenId equals plan.SubscriptionPlanTokenId
        join m in db.Set<AskpearlsPortalApplicationSubscriptionPlanProviderList>().AsNoTracking()
            on p.SubscriptionPlanProviderTokenId equals m.SubscriptionPlanProviderTokenId
        where p.AccountType == "portal" && p.IsActive == true && p.IsVisible == true && p.IsCheckoutEnabled == true &&
            plan.AccountType == "portal" && plan.IsActive == true && plan.IsVisible == true && plan.IsCheckoutEnabled == true &&
            m.AccountType == "portal" && m.IsActive == true && m.IsVisible == true && m.IsCheckoutEnabled == true &&
            m.PaymentProviderCode == "paddle" && m.PaymentEnvironment == "Sandbox" &&
            m.SubscriptionPlanTokenId == plan.SubscriptionPlanTokenId &&
            m.ProviderProductTokenId == p.SubscriptionPlanBillingProviderProductTokenId &&
            p.SubscriptionPlanBillingPaymentCode == "paddle" && p.SubscriptionPlanBillingPaymentEnvironment == "Sandbox" &&
            p.SubscriptionPlanBillingIntervalCode == "month" && p.SubscriptionPlanBillingIntervalFrequency == 1 &&
            p.SubscriptionPlanPriceAmountMinor > 0 && p.CurrencyCode == "USD"
        select p;

    public async Task<Mapping?> FindAsync(string owner, string target, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(owner) || owner == "0" || SubscriptionDowngradePolicy.Rank(target) == 0) return null;
        var rows = await Providers.Where(x => x.OwnerUserTokenId == owner && x.IsActive == true &&
            x.IsVisible == true && x.BillingProviderSubscriptionStatusCode == "active" &&
            x.CurrentPeriodEndUtc > DateTimeOffset.UtcNow.AddHours(1) && x.BillingPeriodCode == "month" &&
            x.CancelAtPeriodEnd != true && x.CurrencyCode == "USD").Take(2).ToListAsync(ct);
        if (rows.Count != 1) return null;
        var p = rows[0];
        // Fail closed if multiple live provider subscriptions, conflicting ownership or a pending change.
        if (await Providers.AnyAsync(x => x.UsubscriptionBillingProviderId != p.UsubscriptionBillingProviderId &&
            (x.ProviderSubscriptionTokenId == p.ProviderSubscriptionTokenId ||
             (x.ProviderCustomerTokenId == p.ProviderCustomerTokenId && x.OwnerUserTokenId != owner) ||
             (x.OwnerUserTokenId == owner && x.BillingProviderSubscriptionStatusCode != "canceled")),ct)) return null;
        if (await Requests.AnyAsync(x => x.ProviderSubscriptionTokenId == p.ProviderSubscriptionTokenId &&
            (x.BillingCheckoutStatusCode == "upgrade_pending" || x.BillingCheckoutStatusCode == SubscriptionDowngradePolicy.Pending),ct)) return null;
        var subscriptions = new Subscription_Repository(db);
        var current = await subscriptions.GetCurrentAsync(owner, ct);
        if (current == null || current.Status != "active" || current.SubscriptionTokenId != p.SubscriptionTokenId ||
            current.CancelAtPeriodEnd || string.IsNullOrEmpty(p.SubscriptionTokenId)) return null;
        var planRows = db.Set<AskpearlsPortalApplicationSubscriptionPlanList>().AsNoTracking()
            .Where(x => x.AccountType == "portal" && x.IsActive == true && x.IsVisible == true);
        var old = await planRows.SingleOrDefaultAsync(x => x.SubscriptionPlanTokenId == p.SubscriptionPlanTokenId,ct);
        var next = await planRows.SingleOrDefaultAsync(x => x.SubscriptionPlanCode == target && x.IsCheckoutEnabled == true,ct);
        if (old == null || next == null || current.Plan != old.SubscriptionPlanName && current.Plan != old.SubscriptionPlanCode ||
            old.SubscriptionPlanMonthlyPriceUsd is not decimal oldPrice || next.SubscriptionPlanMonthlyPriceUsd is not decimal targetPrice ||
            !SubscriptionDowngradePolicy.IsDowngrade(old.SubscriptionPlanCode,next.SubscriptionPlanCode,oldPrice,targetPrice)) return null;
        var prices = await Prices.Where(x => x.SubscriptionPlanTokenId == next.SubscriptionPlanTokenId).Take(2).ToListAsync(ct);
        var prior = await Prices.SingleOrDefaultAsync(x => x.SubscriptionPlanTokenId == old.SubscriptionPlanTokenId &&
            x.SubscriptionPlanBillingProviderPriceTokenId == p.SubscriptionPlanBillingProviderPriceTokenId,ct);
        if (prices.Count != 1 || prior?.SubscriptionPlanPriceAmountMinor is not long priorMinor ||
            prices[0].SubscriptionPlanPriceAmountMinor is not long minor || minor <= 0 || minor >= priorMinor ||
            minor/100m != targetPrice || priorMinor/100m != oldPrice) return null;
        var targetPlan = (await subscriptions.GetPlansAsync(ct)).Single(x => x.Code == target);
        var resources = current.Resources.Select(x => new DowngradeResource(x.Code,x.Used,
            targetPlan.Limits.Single(l => l.Code == x.Code).Value)).ToArray();
        return new(owner,p.SubscriptionTokenId,p.ProviderSubscriptionTokenId ?? "",p.ProviderCustomerTokenId ?? "",
            old.SubscriptionPlanCode!,target,p.SubscriptionPlanBillingProviderPriceTokenId ?? "",
            prices[0].SubscriptionPlanBillingProviderPriceTokenId ?? "", "USD",p.CurrentPeriodEndUtc!.Value,minor,resources);
    }

    public async Task<string> ReserveAsync(Mapping expected, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        var m = await FindAsync(expected.Owner,expected.TargetPlan,ct);
        if (m == null || (m with { Resources = expected.Resources }) != expected ||
            !SubscriptionDowngradePolicy.Fits(m.Resources))
            throw new InvalidOperationException("Subscription, price or usage changed. Refresh the downgrade preview.");
        var price = await Prices.SingleAsync(x => x.SubscriptionPlanBillingProviderPriceTokenId == m.TargetPrice,ct);
        var key = Guid.NewGuid().ToString("D"); var now = DateTime.UtcNow;
        db.Set<AskpearlsPortalUserSubscriptionBillingCheckoutList>().Add(new AskpearlsPortalUserSubscriptionBillingCheckoutList {
            RowViewTokenId = Guid.NewGuid(), AccountType = "portal", OwnerUserTokenId = m.Owner,
            BillingCheckoutTokenId = key, SubscriptionTokenId = m.LocalSubscription,
            ProviderSubscriptionTokenId = m.Subscription, ProviderCustomerTokenId = m.Customer,
            ProviderPriceId = m.TargetPrice, ProviderProductId = price.SubscriptionPlanBillingProviderProductTokenId,
            SubscriptionPlanTokenId = price.SubscriptionPlanTokenId, SubscriptionPlanProviderTokenId = price.SubscriptionPlanProviderTokenId,
            SubscriptionPlanPriceTokenId = price.SubscriptionPlanPriceTokenId, ExpectedAmountMinor = m.TargetMinor,
            CurrencyCode = m.Currency, BillingPeriodCode = "month", PaymentProviderCode = "paddle", PaymentEnvironment = "Sandbox",
            BillingCheckoutStatusCode = SubscriptionDowngradePolicy.Pending, CreatedUtc = now, CreatedDate = now,
            UpdatedDate = now, IsActive = true, IsVisible = true
        });
        // No automatic expiration/retry: an ambiguous Paddle response must be reconciled first.
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return key;
    }
}
