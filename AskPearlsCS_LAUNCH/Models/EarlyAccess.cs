namespace AskPearlsCS_LAUNCH.Models;

public sealed record EarlyAccessRequest(string? Email, bool Consent);
public sealed record EarlyAccessSubscriber(Guid Id, string Email, string? Country, string? CountryCode,
    string? IpAddress, DateTimeOffset SubmittedAtUtc, bool Consent, string Source);
