using Microsoft.EntityFrameworkCore;

namespace AskPearlsCS_DAL.app_Repository;

public sealed partial class Subscription_Repository
{
    public async Task<(
        string PlanCode,
        long Used,
        long? Limit,
        long? Remaining,
        bool Allowed)>
        CheckEntitlementAsync(
            string owner,
            string resourceCode,
            CancellationToken ct = default)
    {
        var current = await GetCurrentAsync(owner, ct);

        if (current is null)
            throw new InvalidOperationException(
                "Subscription account was not found.");

        var resource = current.Resources.SingleOrDefault(x =>
            string.Equals(
                x.Code,
                resourceCode,
                StringComparison.OrdinalIgnoreCase));

        if (resource is null)
            throw new InvalidOperationException(
                $"Resource limit '{resourceCode}' is not configured.");

        return (
            current.Plan.ToLowerInvariant(),
            resource.Used,
            resource.Limit,
            resource.Remaining,
            resource.Limit is null ||
            resource.Used < resource.Limit.Value
        );
    }
}