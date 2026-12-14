using AskPearlsCS_DAL.app_Repository;
using AskPearlsCS_DOMAIN.app_ContractsManager;
using Microsoft.Extensions.Options;
namespace AskPearlsCS_BLL.app_Service;
public sealed class Billing_Service(IBilling_Repository repository, ISubscription_Service subscription, IPaddle_Repository paddle, IOptions<PaddleOptions> options) : IBilling_Service
{
    public async Task<BillingOverviewDto?> GetOverviewAsync(string owner, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(owner) || owner.Trim() == "0") throw new ArgumentException("Owner required.");
        var current = await subscription.GetCurrentAsync(owner, ct);
        if (current is null) return null;
        var plans = (await subscription.GetPlansAsync(ct)).Select(p => new BillingPlanDto(p.Code, p.Name, p.MonthlyPriceUsd, p.Description, p.Limits.Select(l => new BillingLimitDto(l.Code, l.Value)).ToArray())).ToArray();
        var history = await subscription.GetHistoryAsync(owner, ct);
        var settings = options.Value;
        var enabled = settings.Enabled && settings.Environment == "Sandbox" && !string.IsNullOrWhiteSpace(settings.ApiKey) && !string.IsNullOrWhiteSpace(settings.ClientSideToken) && !string.IsNullOrWhiteSpace(settings.WebhookSecret);
        if (enabled)
        {
            foreach (var plan in plans.Where(p => p.MonthlyPriceUsd > 0))
            {
                if (await paddle.PriceAsync("Sandbox", plan.Code, "month", ct) is not { } price || !price.StartsWith("pri_", StringComparison.Ordinal)) { enabled = false; break; }
            }
            enabled = enabled && plans.Any(p => p.MonthlyPriceUsd > 0);
        }
        return new(current, plans, history, enabled, enabled ? "Paddle Sandbox checkout configured" : "Sandbox checkout unavailable");
    }
}
