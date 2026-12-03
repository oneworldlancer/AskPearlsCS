using AskPearlsCS_DAL.DBContext;
using AskPearlsCS_DAL.DBModels;
using Microsoft.EntityFrameworkCore;
namespace AskPearlsCS_DAL.app_Repository;
public sealed class SubscriptionUpgrade_Repository(DBContextModel db)
{
    public sealed record Mapping(string? Subscription, string? Customer, string? CurrentPrice, string? TargetPrice);
    public async Task<Mapping?> FindAsync(string owner, string target, CancellationToken ct)
    {
        var providers = db.Set<AskpearlsPortalUserSubscriptionBillingProviderList>().AsNoTracking().Where(x => x.AccountType == "portal" && x.PaymentProviderCode == "paddle" && x.PaymentEnvironment == "Sandbox");
        var rows = await providers.Where(x => x.OwnerUserTokenId == owner && x.IsActive == true && x.IsVisible == true && x.BillingProviderSubscriptionStatusCode == "active" && x.CurrentPeriodEndUtc > DateTimeOffset.UtcNow && x.BillingPeriodCode == "month" && x.CancelAtPeriodEnd != true).OrderBy(x => x.UsubscriptionBillingProviderId).Take(2).ToListAsync(ct);
        if (rows.Count != 1) return null;
        var r = rows[0];
        if (string.IsNullOrWhiteSpace(r.ProviderSubscriptionTokenId) || string.IsNullOrWhiteSpace(r.ProviderCustomerTokenId)) return null;
        if (await providers.AnyAsync(x => (x.ProviderSubscriptionTokenId == r.ProviderSubscriptionTokenId || x.ProviderCustomerTokenId == r.ProviderCustomerTokenId) && (x.OwnerUserTokenId == null || x.OwnerUserTokenId != owner), ct)) return null;
        var plans = db.Set<AskpearlsPortalApplicationSubscriptionPlanList>().AsNoTracking().Where(x => x.AccountType == "portal" && x.IsActive == true && x.IsVisible == true);
        var current = await plans.SingleOrDefaultAsync(x => x.SubscriptionPlanTokenId == r.SubscriptionPlanTokenId, ct);
        if (current == null || current.SubscriptionPlanMonthlyPriceUsd == null) return null;
        var prices = await (from p in db.Set<AskpearlsPortalApplicationSubscriptionPlanPriceList>().AsNoTracking()
            join plan in plans on p.SubscriptionPlanTokenId equals plan.SubscriptionPlanTokenId
            join m in db.Set<AskpearlsPortalApplicationSubscriptionPlanProviderList>().AsNoTracking() on p.SubscriptionPlanProviderTokenId equals m.SubscriptionPlanProviderTokenId
            where plan.SubscriptionPlanCode == target && plan.SubscriptionPlanMonthlyPriceUsd > current.SubscriptionPlanMonthlyPriceUsd && plan.IsCheckoutEnabled == true
            && p.AccountType == "portal" && p.IsActive == true && p.IsVisible == true && p.IsCheckoutEnabled == true
            && p.SubscriptionPlanBillingPaymentCode == "paddle" && p.SubscriptionPlanBillingPaymentEnvironment == "Sandbox" && p.SubscriptionPlanBillingIntervalCode == "month" && p.SubscriptionPlanBillingIntervalFrequency == 1 && p.SubscriptionPlanPriceAmountMinor > 0 && p.CurrencyCode == r.CurrencyCode
            && m.AccountType == "portal" && m.IsActive == true && m.IsVisible == true && m.IsCheckoutEnabled == true && m.PaymentProviderCode == "paddle" && m.PaymentEnvironment == "Sandbox" && m.SubscriptionPlanTokenId == plan.SubscriptionPlanTokenId && m.ProviderProductTokenId == p.SubscriptionPlanBillingProviderProductTokenId
            orderby p.UsubscriptionPlanPriceId select p.SubscriptionPlanBillingProviderPriceTokenId).Take(2).ToListAsync(ct);
        return prices.Count == 1 ? new(r.ProviderSubscriptionTokenId,r.ProviderCustomerTokenId,r.SubscriptionPlanBillingProviderPriceTokenId,prices[0]) : null;
    }
}
