using AskPearlsCS_DAL.DBModels;

namespace AskPearlsCS_DAL.app_Repository;

public interface IGoogleAuth_Repository
{
    Task<(UserLogin Login, bool IsNewUser)?> ProvisionGoogleUserAsync(
        string googleId, string email, string name, string? givenName, string? familyName, bool emailIsAuthoritative, string? googleAvatarImageUrl,
        CancellationToken cancellationToken);
}
