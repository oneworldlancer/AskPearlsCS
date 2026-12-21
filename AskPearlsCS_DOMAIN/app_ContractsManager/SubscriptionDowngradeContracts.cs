namespace AskPearlsCS_DOMAIN.app_ContractsManager;

public sealed record DowngradeResource(string Code, long Used, long? TargetLimit)
{
    public bool Fits => Used >= 0 && (TargetLimit == null || TargetLimit >= 0 && Used <= TargetLimit);
}
public sealed record DowngradeConfirmation(string NextAmountMinor, string Currency, DateTimeOffset NextBilledAt,
    bool AcceptImmediateAccessAndNoCredit, string CurrentPlan);

public static class SubscriptionDowngradePolicy
{
    public const string BillingMode = "do_not_bill";
    public const string Pending = "downgrade_pending";
    public const string Completed = "downgrade_completed";
    private static readonly string[] Required = ["widgets", "domains", "sessions_monthly", "decisions_monthly"];
    public static int Rank(string? plan) => plan?.ToLowerInvariant() switch
    {
        "starter" => 1, "professional" => 2, "premium" => 3, _ => 0
    };
    public static bool IsDowngrade(string? source, string? target, decimal sourcePrice, decimal targetPrice) =>
        Rank(target) > 0 && Rank(source) > Rank(target) && targetPrice > 0 && targetPrice < sourcePrice;
    public static bool Fits(IReadOnlyList<DowngradeResource> resources) =>
        resources.Count == Required.Length && Required.All(code =>
            resources.Count(r => r.Code == code) == 1 && resources.Single(r => r.Code == code).Fits);
    public static bool ConfirmationMatches(DowngradeConfirmation request,string currentPlan,string amount,string currency,DateTimeOffset date) =>
        request.AcceptImmediateAccessAndNoCredit && request.CurrentPlan == currentPlan &&
        request.NextAmountMinor == amount && request.Currency == currency && request.NextBilledAt == date;
}
