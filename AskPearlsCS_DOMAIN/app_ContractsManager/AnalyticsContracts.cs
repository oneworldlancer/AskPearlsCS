namespace AskPearlsCS_DOMAIN.app_ContractsManager;

public sealed record AnalyticsWidgetDto(string PublicKey, string Name, string Status, long Views, long Interactions, long Started, long Completed, long Recommendations, double CompletionRate)
{
    public long CtaClicks { get; init; }
    public double RecommendationCtr => Recommendations == 0 ? 0 : Math.Round(100.0 * CtaClicks / Recommendations, 2);
}
public sealed record AnalyticsEventDto(string Id, string PublicKey, string WidgetName, string Type, string Title, string Detail, DateTime OccurredAtUtc);
public sealed record AnalyticsDayDto(string Date, long Views, long Interactions);
public sealed record AnalyticsTotalsDto(long Views, long Interactions, long Started, long Completed, long Recommendations, double CompletionRate)
{
    public long CtaClicks { get; init; }
    public double RecommendationCtr => Recommendations == 0 ? 0 : Math.Round(100.0 * CtaClicks / Recommendations, 2);
}
public sealed record AnalyticsDashboardDto(AnalyticsTotalsDto Totals, AnalyticsTotalsDto Previous, IReadOnlyList<AnalyticsWidgetDto> Widgets, IReadOnlyList<AnalyticsDayDto> Chart, IReadOnlyList<AnalyticsEventDto> Activities)
{
    public int ActivityPage { get; init; } = 1;
    public int ActivityPageSize { get; init; } = 100;
    public int ActivityTotalCount { get; init; }
    public int ActivityTotalPages => (int)Math.Ceiling((double)ActivityTotalCount / ActivityPageSize);
}

