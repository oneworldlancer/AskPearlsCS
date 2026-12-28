namespace AskPearlsCS_BLL.app_Service;

public interface IAccountProvisioning_Service
{
    // Only called after the Google token and verified email are validated.
    Task<GoogleAuthResult?> ProvisionVerifiedGoogleUserAsync(
        string googleId, string email, string name, string? givenName, string? familyName, bool emailIsAuthoritative, string? googleAvatarImageUrl,
        CancellationToken ct);
}
