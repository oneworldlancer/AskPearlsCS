using AskPearlsCS_DAL.DBContext;
using AskPearlsCS_DAL.DBModels;
using Microsoft.EntityFrameworkCore;
namespace AskPearlsCS_DAL.app_Repository;
public sealed class BillingCustomer_Repository(DBContextModel db)
{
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
