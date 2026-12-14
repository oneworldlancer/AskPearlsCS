using AskPearlsCS_DAL.app_Repository;
using AskPearlsCS_DOMAIN.app_ContractsManager;

namespace AskPearlsCS_BLL.app_Service;

public sealed class Subscription_Service : ISubscription_Service
{
    private readonly ISubscription_Repository _repository;
    public Subscription_Service(ISubscription_Repository repository) => _repository = repository;

    private static string Owner(string? owner) =>
        string.IsNullOrWhiteSpace(owner) || owner.Trim() == "0"
            ? throw new ArgumentException("A valid authenticated owner is required.")
            : owner.Trim();

    public Task<IReadOnlyList<SubscriptionPlanDto>> GetPlansAsync(CancellationToken ct = default) => _repository.GetPlansAsync(ct);
    public Task<bool> EnsureFreeAsync(string owner, CancellationToken ct = default) => _repository.EnsureFreeAsync(Owner(owner), ct);
    public Task<SubscriptionCurrentDto?> GetCurrentAsync(string owner, CancellationToken ct = default) => _repository.GetCurrentAsync(Owner(owner), ct);
    public Task<IReadOnlyList<SubscriptionHistoryDto>> GetHistoryAsync(string owner, CancellationToken ct = default) => _repository.GetHistoryAsync(Owner(owner), ct);
}
