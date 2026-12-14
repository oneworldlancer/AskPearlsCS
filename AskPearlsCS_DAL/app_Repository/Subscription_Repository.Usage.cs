using AskPearlsCS_DOMAIN.app_ContractsManager;
using Microsoft.EntityFrameworkCore;

namespace AskPearlsCS_DAL.app_Repository;

public sealed partial class Subscription_Repository
{
    private async Task<IReadOnlyList<SubscriptionUsageDto>> GetResourceUsageAsync(
        string owner, SubscriptionPlanDto plan, int widgets, DateTime now, CancellationToken ct)
    {
        var start = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var end = start.AddMonths(1);
        var domains = await _db.AskpearlsPortalUserAccountDomainLists.AsNoTracking()
            .LongCountAsync(x => x.OwnerUserTokenId == owner && x.IsActive == true && x.IsVisible == true, ct);
        var sessions = await _db.AskpearlsPortalUserWebsiteWidgetSessionLists.AsNoTracking()
            .LongCountAsync(x => x.OwnerUserTokenId == owner && x.CreatedAtUtc >= start && x.CreatedAtUtc <= now, ct);
        var completed = new[] { "completed", "complete", "session_completed", "widget_completed" };
        var decisions = await _db.AskpearlsPortalUserWebsiteWidgetEventLists.AsNoTracking()
            .Where(x => x.OwnerUserTokenId == owner && x.CreatedAtUtc >= start && x.CreatedAtUtc <= now
                && completed.Contains((x.WidgetEventCode ?? x.WidgetEventType ?? "").Trim().ToLower()))
            .LongCountAsync(ct);
        SubscriptionUsageDto Metric(string code, long used, bool monthly = false)
        {
            var configured = plan.Limits.Single(x => string.Equals(x.Code, code, StringComparison.OrdinalIgnoreCase));
            var limit = configured.Value;
            if (limit is < 0) throw new InvalidOperationException("Invalid resource limit: " + code);
            return new(code, used, limit, limit.HasValue ? Math.Max(0L, limit.Value - used) : null,
                monthly ? start : null, monthly ? end : null);
        }
        return new[] { Metric("widgets", widgets), Metric("domains", domains),
            Metric("sessions_monthly", sessions, true), Metric("decisions_monthly", decisions, true) };
    }
}
