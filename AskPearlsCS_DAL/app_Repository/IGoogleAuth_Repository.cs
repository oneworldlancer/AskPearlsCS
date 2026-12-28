namespace AskPearlsCS_DAL.app_Repository;

public interface IGoogleAuth_Repository
{
    Task<(long UserId, string Email, string? FirstName, bool IsNewUser)?> ProvisionGoogleUserAsync(
        string googleId, string email, string name, string? givenName, string? familyName, bool emailIsAuthoritative, string? googleAvatarImageUrl,
        CancellationToken cancellationToken);
}
