using AskPearlsCS_DAL.DBContext;
using AskPearlsCS_DAL.DBModels;
using Microsoft.EntityFrameworkCore;
namespace AskPearlsCS_DAL.app_Repository;
public sealed class BillingCustomer_Repository(DBContextModel db)
{
    // The browser never supplies a provider subscription or customer identifier.
    public async Task<string?> FindLifecycleSubscriptionAsync(string owner, string customer, bool reactivate, CancellationToken ct)
    {
        var providers = db.Set<AskpearlsPortalUserSubscriptionBillingProviderList>().AsNoTracking()
            .Where(x => x.AccountType == "portal" && x.PaymentProviderCode == "paddle" && x.PaymentEnvironment == "Sandbox");
        var candidates = await providers.Where(x => x.OwnerUserTokenId == owner &&
            x.ProviderCustomerTokenId == customer && x.IsActive == true && x.IsVisible == true &&
            x.BillingProviderSubscriptionStatusCode == "active" && (reactivate ? x.CancelAtPeriodEnd == true : x.CancelAtPeriodEnd != true) &&
            x.CurrentPeriodEndUtc > DateTimeOffset.UtcNow).Take(2).ToListAsync(ct);
        if (candidates.Count != 1) return null;
        var p = candidates[0];
        if (string.IsNullOrWhiteSpace(p.ProviderSubscriptionTokenId) ||
            await providers.AnyAsync(x => x.UsubscriptionBillingProviderId != p.UsubscriptionBillingProviderId &&
                (x.ProviderSubscriptionTokenId == p.ProviderSubscriptionTokenId ||
                 (x.OwnerUserTokenId == owner && x.BillingProviderSubscriptionStatusCode != "canceled")), ct)) return null;
        var current = await new Subscription_Repository(db).GetCurrentAsync(owner, ct);
        if (current == null || current.Status != "active" || current.CancelAtPeriodEnd != reactivate ||
            current.SubscriptionTokenId != p.SubscriptionTokenId ||
            string.Equals(current.Plan, "free", StringComparison.OrdinalIgnoreCase)) return null;
        if (await db.Set<AskpearlsPortalUserSubscriptionBillingCheckoutList>().AnyAsync(x =>
            x.AccountType == "portal" && x.PaymentProviderCode == "paddle" && x.PaymentEnvironment == "Sandbox" &&
            x.ProviderSubscriptionTokenId == p.ProviderSubscriptionTokenId &&
            (x.BillingCheckoutStatusCode == "upgrade_pending" || x.BillingCheckoutStatusCode == "downgrade_pending"), ct)) return null;
        return p.ProviderSubscriptionTokenId;
    }

    // Only classify a genuinely unbilled Free account as an empty billing state.
    // Historical, inactive, ambiguous and other-environment records must not be
    // silently hidden. A checkout record may represent an unsettled payment.
    public async Task<bool> IsUnbilledFreeAsync(string owner, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(owner) || owner == "0") return false;
        if (await db.Set<AskpearlsPortalUserSubscriptionBillingProviderList>()
            .AsNoTracking().AnyAsync(x => x.OwnerUserTokenId == owner, ct)) return false;
        if (await db.Set<AskpearlsPortalUserSubscriptionBillingCheckoutList>()
            .AsNoTracking().AnyAsync(x => x.OwnerUserTokenId == owner, ct)) return false;
        if (await db.AskpearlsPortalUserSubscriptionLists.AsNoTracking()
            .AnyAsync(x => x.OwnerUserTokenId == owner &&
                (x.SubscriptionCode == null || x.SubscriptionCode.Trim().ToLower() != "free" ||
                 x.SubscriptionPlan == null || x.SubscriptionPlan.Trim().ToLower() != "free"), ct))
            return false;

        var current = await new Subscription_Repository(db).GetCurrentAsync(owner, ct);
        return current is { IsProvisioned: true, Status: "active" } &&
            string.Equals(current.Plan, "free", StringComparison.OrdinalIgnoreCase);
    }

    public async Task<string?> FindAsync(string owner, CancellationToken ct)
    {
        var rows = db.Set<AskpearlsPortalUserSubscriptionBillingProviderList>().AsNoTracking()
            .Where(x => x.AccountType == "portal" && x.PaymentProviderCode == "paddle" && x.PaymentEnvironment == "Sandbox");
        var ids = await rows.Where(x => x.OwnerUserTokenId == owner && x.IsActive == true && x.IsVisible == true && x.ProviderCustomerTokenId != null && x.ProviderCustomerTokenId.StartsWith("ctm_"))
            .Select(x => x.ProviderCustomerTokenId).Distinct().Take(2).ToListAsync(ct);
        if (ids.Count != 1) return null;
        var id = ids[0];
        if (await rows.AnyAsync(x => x.ProviderCustomerTokenId == id && (x.OwnerUserTokenId == null || x.OwnerUserTokenId != owner), ct)) return null;
        return id;
    }
}

