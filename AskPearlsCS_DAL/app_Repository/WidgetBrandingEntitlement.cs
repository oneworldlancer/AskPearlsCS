namespace AskPearlsCS_DAL.app_Repository;

/// <summary>Authorizes white-label branding against the effective subscription.</summary>
public sealed class WidgetBrandingEntitlement : IWidgetBrandingEntitlement
{
    private readonly ISubscription_Repository _subscriptions;
    private readonly HashSet<string> _eligiblePlans;

    public WidgetBrandingEntitlement(ISubscription_Repository subscriptions,
        IEnumerable<string> eligiblePlans)
    {
        _subscriptions = subscriptions;
        _eligiblePlans = new HashSet<string>(eligiblePlans, StringComparer.OrdinalIgnoreCase);
        _eligiblePlans.Remove("Free");
        _eligiblePlans.Remove("0");
        _eligiblePlans.Remove("");
    }

    public async Task<bool> CanUseWhiteLabelAsync(string ownerUserTokenId)
    {
        if (string.IsNullOrWhiteSpace(ownerUserTokenId) || ownerUserTokenId.Trim() == "0")
            return false;
        var current = await _subscriptions.GetCurrentAsync(ownerUserTokenId);
        return current is not null &&
            string.Equals(current.Status, "active", StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrWhiteSpace(current.Plan) &&
            _eligiblePlans.Contains(current.Plan.Trim());
    }
}
