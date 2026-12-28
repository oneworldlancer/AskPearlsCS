using AskPearlsCS_DAL.app_Repository;

namespace AskPearlsCS_BLL.app_Service;

public sealed class AccountProvisioning_Service(IGoogleAuth_Repository repository) : IAccountProvisioning_Service
{
    public async Task<GoogleAuthResult?> ProvisionVerifiedGoogleUserAsync(
        string googleId, string email, string name, string? givenName, string? familyName, bool emailIsAuthoritative, string? googleAvatarImageUrl,
        CancellationToken ct)
    {
        var result = await repository.ProvisionGoogleUserAsync(
            googleId, email, name, givenName, familyName, emailIsAuthoritative, googleAvatarImageUrl, ct);
        if (result is not { } account) return null;

        return new GoogleAuthResult(account.Login.UserId, account.Login.MailId,
            account.Login.FirstName, account.IsNewUser);
    }
}
