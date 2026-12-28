using Google.Apis.Auth;
using AskPearlsCS_DOMAIN.app_Helpers;

namespace AskPearlsCS_BLL.app_Service;

public sealed class GoogleAuth_Service : IGoogleAuth_Service
{
    private readonly IAccountProvisioning_Service _provisioning;

    public GoogleAuth_Service(IAccountProvisioning_Service provisioning)
    {
        _provisioning = provisioning;
    }

    public async Task<GoogleAuthResult?> ValidateAndProvisionAsync(
        string idToken,
        string googleClientId,
        CancellationToken cancellationToken)
    {
        var payload = await GoogleJsonWebSignature.ValidateAsync(
            idToken,
            new GoogleJsonWebSignature.ValidationSettings
            {
                Audience = new[] { googleClientId }
            });

        if (string.IsNullOrWhiteSpace(payload.Subject) ||
            string.IsNullOrWhiteSpace(payload.Email) ||
            payload.EmailVerified != true)
        {
            return null;
        }

        var googleId = payload.Subject;
        var email = payload.Email.Trim().ToLowerInvariant();
        var name = string.IsNullOrWhiteSpace(payload.Name)
            ? email
            : payload.Name.Trim();

        if (email.Length > 45 || googleId.Length > 50)
            return null;

        var emailIsAuthoritative = email.EndsWith("@gmail.com", StringComparison.OrdinalIgnoreCase)
            || !string.IsNullOrWhiteSpace(payload.HostedDomain);

        return await _provisioning.ProvisionVerifiedGoogleUserAsync(
            googleId, email, name, payload.GivenName, payload.FamilyName, emailIsAuthoritative,
            GoogleAvatarUrl.Normalize(payload.Picture),
            cancellationToken);
    }
}
