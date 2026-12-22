namespace AskPearlsCS_DOMAIN.app_Service;

public sealed record PortalStatus(
    string StatusCode,
    string? MaintenanceTitle,
    string? MaintenanceMessage,
    DateTime? MaintenanceEndAtUtc)
{
    public const string DefaultTitle = "We’ll be back shortly.";
    public const string DefaultMessage =
        "AskPearls is undergoing scheduled maintenance to improve your experience. Thank you for your patience.";

    public bool IsActive => string.Equals(StatusCode, "active", StringComparison.OrdinalIgnoreCase);
    public bool IsScheduledMaintenance => string.Equals(StatusCode, "maintenance", StringComparison.OrdinalIgnoreCase);
    public string Title => string.IsNullOrWhiteSpace(MaintenanceTitle) ? DefaultTitle : MaintenanceTitle;
    public string Message => string.IsNullOrWhiteSpace(MaintenanceMessage) ? DefaultMessage : MaintenanceMessage;

    public static PortalStatus Unavailable { get; } = new(
        "unavailable", DefaultTitle,
        "AskPearls is temporarily unavailable. Please try again later. Thank you for your patience.", null);
}

public interface IPortalStatus_Service
{
    Task<PortalStatus> GetAsync(CancellationToken cancellationToken = default);
}
