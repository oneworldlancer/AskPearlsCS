using AskPearlsCS_DAL.app_Repository;

using AskPearlsCS_DOMAIN.app_ContractsManager;
namespace AskPearlsCS_BLL.app_Service;

public sealed class Analytics_Service(IAnalytics_Repository repository) : IAnalytics_Service
{
    public Task<AnalyticsDashboardDto> GetAsync(string owner, int days, string? publicKey, string? activityType, CancellationToken ct, int activityPage = 1, int activityPageSize = 5)
    {
        if (days is not (7 or 30 or 90)) throw new ArgumentOutOfRangeException(nameof(days));
        if (activityType is not null and not ("all" or "started" or "completed" or "recommended" or "published" or "interaction" or "system" or "clicked" or "answered")) throw new ArgumentException("Invalid activity type.");
        if (activityPage < 1 || activityPageSize is not (5 or 10 or 25 or 50 or 100)) throw new ArgumentOutOfRangeException(nameof(activityPage));
        return repository.GetAsync(owner, days, publicKey, activityType, ct, activityPage, activityPageSize);
    }
}

