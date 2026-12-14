using System;
using System.Collections.Generic;

namespace AskPearlsCS_DOMAIN.app_ContractsManager;

public sealed record SubscriptionResourceLimitDto(string Code, long? Value, string ResetPeriodCode);
public sealed record SubscriptionPlanDto(
    string Code, string Name, decimal MonthlyPriceUsd, int? WidgetLimit,
    string Description, bool IsAvailableForCheckout)
{
    public IReadOnlyList<SubscriptionResourceLimitDto> Limits { get; init; } = Array.Empty<SubscriptionResourceLimitDto>();
}
public sealed record SubscriptionCurrentDto(
    string Plan, string Status, int WidgetsCreated, int? WidgetLimit,
    int? WidgetsRemaining, bool IsProvisioned, string? SubscriptionTokenId,
    DateTime? CurrentPeriodStartUtc, DateTime? CurrentPeriodEndUtc,
    bool CancelAtPeriodEnd, bool CanCheckout)
{
    public IReadOnlyList<SubscriptionUsageDto> Resources { get; init; } = Array.Empty<SubscriptionUsageDto>();
}
public sealed record SubscriptionUsageDto(string Code, long Used, long? Limit, long? Remaining, DateTime? PeriodStartUtc, DateTime? PeriodEndUtc);
public sealed record SubscriptionHistoryDto(
    string TokenId, string Plan, string Status, DateTime? CreatedAtUtc,
    DateTime? PeriodStartUtc, DateTime? PeriodEndUtc);
