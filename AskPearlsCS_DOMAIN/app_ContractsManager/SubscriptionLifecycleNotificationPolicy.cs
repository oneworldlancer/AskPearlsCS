using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace AskPearlsCS_DOMAIN.app_ContractsManager;

// Only known scheduled end-of-period cancellations qualify. An ordinary renewal,
// declined payment, immediate cancellation or a stale/expired local date does not.
public static class SubscriptionLifecycleNotificationPolicy
{
    public const string ExpiringSoon = "SUBSCRIPTION_EXPIRING_SOON";
    public const string Expired = "SUBSCRIPTION_EXPIRED";
    public static readonly TimeSpan ReminderWindow = TimeSpan.FromDays(7);

    public static bool ReminderDue(string? status, string? action,
        DateTimeOffset? scheduledAt, DateTimeOffset? periodEnd, DateTimeOffset now) =>
        status == "active" && action == "cancel" &&
        scheduledAt.HasValue && periodEnd.HasValue && scheduledAt.Value == periodEnd.Value &&
        scheduledAt.Value > now && scheduledAt.Value <= now.Add(ReminderWindow);

    public static bool EndConfirmed(string? priorStatus, string? priorAction,
        DateTimeOffset? scheduledAt, DateTimeOffset? priorPeriodEnd,
        string? status, DateTimeOffset? canceledAt, DateTimeOffset now) =>
        (priorStatus is "active" or "past_due") && priorAction == "cancel" &&
        scheduledAt.HasValue && priorPeriodEnd.HasValue && scheduledAt.Value == priorPeriodEnd.Value &&
        status == "canceled" && canceledAt.HasValue &&
        canceledAt.Value >= scheduledAt.Value && canceledAt.Value <= now;

    // Stable per provider subscription + scheduled UTC end. Same length as WidgetPublicKey,
    // but not a widget key and never exposed as one by the notification repository.
    public static string ReminderKey(string providerSubscription, DateTimeOffset end) =>
        "bn_" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            "paddle:Sandbox:" + ExpiringSoon + ":" + providerSubscription + ":" +
            end.UtcDateTime.ToString("O", CultureInfo.InvariantCulture))))[..32].ToLowerInvariant();

    public static string FormatUtc(DateTimeOffset value) =>
        value.UtcDateTime.ToString("dd MMM yyyy, HH:mm 'UTC'", CultureInfo.InvariantCulture);
}

public sealed record SubscriptionExpiryCandidate(long Id, string Owner, string LocalSubscription,
    string ProviderSubscription, string Customer, DateTimeOffset End);
