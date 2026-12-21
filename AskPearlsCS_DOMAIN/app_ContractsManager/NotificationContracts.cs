namespace AskPearlsCS_DOMAIN.app_ContractsManager;

public sealed record NotificationDto(
    long Id, string TokenId, string Code, string Type,
    string Title, string Message, string ActionUrl,
    bool IsRead, DateTime? CreatedAtUtc, DateTime? ReadAtUtc, string? WidgetPublicKey = null);

public sealed record NotificationPageDto(
    IReadOnlyList<NotificationDto> Items, int UnreadCount, int TotalCount);

public sealed record NotificationCreateRequest(
    string RecipientOwnerUserTokenId, string Code, string Type,
    string Title, string Message, string? ActionUrl = null,
    string? OrganizationTokenId = null, string? CompanyTokenId = null,
    string? Value = null, string? WidgetPublicKey = null);

public sealed record NotificationPreferencesDto(
    bool NonEssentialNotifications = true,
    bool EmailNotifications = true,
    bool ActivityReports = true,
    bool ProductUpdates = false,
    bool SecurityAlerts = true);


// NotificationValue is already persisted. Widget keys use the same public ID
// format as the widget API. Never expose arbitrary legacy NotificationValue data.
public static class NotificationWidgetKey
{
    public static string? Normalize(string? value)
    {
        var key = value?.Trim();
        if (key is null || key.Length != 35 || !key.StartsWith("pk_", StringComparison.Ordinal))
            return null;
        return key[3..].All(Uri.IsHexDigit) ? key : null;
    }
}
