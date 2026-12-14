using AskPearlsCS_DAL.DBModels;
using AskPearlsCS_DOMAIN.app_ContractsManager;
using Microsoft.EntityFrameworkCore;

namespace AskPearlsCS_DAL.app_Repository;

public sealed partial class Subscription_Repository
{
    public async Task<IReadOnlyList<SubscriptionPlanDto>> GetPlansAsync(CancellationToken ct = default)
    {
        var plans = await _db.Set<AskpearlsPortalApplicationSubscriptionPlanList>().AsNoTracking()
            .Where(x => x.IsActive == true && x.IsVisible == true)
            .OrderBy(x => x.ItemOrder).ThenBy(x => x.UsubscriptionPlanId).ToListAsync(ct);
        var limits = await _db.Set<AskpearlsPortalApplicationSubscriptionPlanLimitList>().AsNoTracking()
            .Where(x => x.IsActive == true && x.IsVisible == true).ToListAsync(ct);
        var prices = await _db.Set<AskpearlsPortalApplicationSubscriptionPlanPriceList>().AsNoTracking()
            .Where(x => x.IsActive == true && x.IsVisible == true).ToListAsync(ct);
        var comparer = StringComparer.OrdinalIgnoreCase;
        var result = new List<SubscriptionPlanDto>();
        var codes = new HashSet<string>(comparer);
        foreach (var p in plans)
        {
            var code = Clean(p.SubscriptionPlanCode);
            var token = Clean(p.SubscriptionPlanTokenId);
            if (code.Length == 0 || token.Length == 0 || !codes.Add(code))
                throw new InvalidOperationException("Invalid or duplicate active subscription plan.");
            var resources = limits.Where(x => comparer.Equals(Clean(x.SubscriptionPlanTokenId), token))
                .Select(x => new SubscriptionResourceLimitDto(Clean(x.SubscriptionPlanLimitCode),
                    x.SubscriptionPlanLimitValue, Clean(x.SubscriptionPlanLimitResetPeriodCode))).ToArray();
            foreach (var required in new[] { "widgets", "domains", "sessions_monthly", "decisions_monthly" })
                if (resources.Count(x => comparer.Equals(x.Code, required)) != 1)
                    throw new InvalidOperationException($"Missing or duplicate {required} limit for {code}.");
            if (resources.Any(x => x.Value < 0)) throw new InvalidOperationException("Negative resource limit.");
            var widget = resources.Single(x => comparer.Equals(x.Code, "widgets")).Value;
            var monthly = prices.Where(x => comparer.Equals(Clean(x.SubscriptionPlanTokenId), token)
                && comparer.Equals(Clean(x.CurrencyCode), "USD")
                && (new[] { "month", "monthly" }).Contains(Clean(x.SubscriptionPlanBillingIntervalCode), comparer)
                && x.SubscriptionPlanBillingIntervalFrequency == 1).ToArray();
            decimal amount;
            if (comparer.Equals(code, "free")) amount = p.SubscriptionPlanMonthlyPriceUsd == 0m ? 0m : throw new InvalidOperationException("Invalid free plan price.");
            else
            {
                if (monthly.Length != 1 || monthly[0].SubscriptionPlanPriceAmountMinor is not long minor || minor <= 0)
                    throw new InvalidOperationException($"Missing or ambiguous monthly USD price for {code}.");
                amount = minor / 100m;
            }
            result.Add(new SubscriptionPlanDto(code, Clean(p.SubscriptionPlanName), amount,
                widget.HasValue ? checked((int)widget.Value) : null,
                Clean(p.SubscriptionPlanDescriptionShort), false) { Limits = resources });
        }
        return result;
    }
}
