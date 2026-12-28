using System.Data;
using AskPearlsCS_DAL.DBContext;
using AskPearlsCS_DAL.DBModels;
using Microsoft.EntityFrameworkCore;

namespace AskPearlsCS_DAL.app_Repository;

public sealed class GoogleAuth_Repository(
    DBContextModel db, IAccountProvisioning_Repository provisioning) : IGoogleAuth_Repository
{
    public async Task<(UserLogin Login, bool IsNewUser)?> ProvisionGoogleUserAsync(
        string googleId, string email, string name, string? givenName, string? familyName, bool emailIsAuthoritative, string? googleAvatarImageUrl,
        CancellationToken cancellationToken)
    {
        // Both lookup and insertion occur under the same transaction so
        // concurrent first callbacks cannot silently create duplicate users.
        await using var transaction = await db.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);

        var login = await db.UserLogins.SingleOrDefaultAsync(
            x => x.SocialUserId == googleId, cancellationToken);
        if (login is null)
        {
            login = await db.UserLogins.SingleOrDefaultAsync(
                x => x.MailId == email, cancellationToken);
        }

        if (login is not null)
        {
            if (!string.Equals(login.MailId?.Trim(), email, StringComparison.OrdinalIgnoreCase) ||
                (!string.IsNullOrWhiteSpace(login.SocialUserId) &&
                    !string.Equals(login.SocialUserId, googleId, StringComparison.Ordinal)))
                throw new UnauthorizedAccessException("Google account does not match the existing account.");

            var user = await db.AskpearlsPortalUserLists.SingleOrDefaultAsync(
                x => x.UserId == login.UserId, cancellationToken);
            // Never turn a disabled or hidden account back on during login.
            if (user is null || user.IsActive == false || user.IsVisible == false ||
                string.IsNullOrWhiteSpace(user.OwnerUserTokenId) || user.OwnerUserTokenId.Trim() == "0" ||
                !string.Equals(user.EmailAddress?.Trim(), email, StringComparison.OrdinalIgnoreCase))
                return null;

            // Portal claims are currently resolved by email. Reject ambiguous
            // application email identities rather than selecting an arbitrary owner.
            if (await db.AskpearlsPortalUserLists.AnyAsync(x =>
                x.UserId != user.UserId && x.EmailAddress == email, cancellationToken))
                return null;

            if (string.IsNullOrWhiteSpace(login.SocialUserId))
            {
                if (!emailIsAuthoritative)
                    return null; // Existing account must be linked using a separate verified flow.
                login.SocialUserId = googleId;
                login.SocialUserName = Limit(name, 50);
                login.LoginType = "Google";
                await db.SaveChangesAsync(cancellationToken);
            }
            await provisioning.InitializeAsync(user, false, googleAvatarImageUrl, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return (login, false);
        }

        // Google must be authoritative for new email-based accounts. A third-party
        // email claim alone cannot prove that the same mailbox is still controlled.
        if (!emailIsAuthoritative) return null;

        // Do not create a second application user for an orphaned email.
        if (await db.AskpearlsPortalUserLists.AnyAsync(x =>
            x.EmailAddress == email || x.Email == email, cancellationToken))
            return null;

        var now = DateTime.UtcNow;
        var firstName = Limit(string.IsNullOrWhiteSpace(givenName) ? name : givenName.Trim(), 100);
        var lastName = string.IsNullOrWhiteSpace(familyName) ? "0" : Limit(familyName.Trim(), 100);

        var portalUser = new AskpearlsPortalUserList
        {
            RowViewTokenId = Guid.NewGuid(),
            RowDataTokenId = Guid.NewGuid().ToString("N"),
            OwnerUserTokenId = Guid.NewGuid().ToString("N"),
            AccountType = "personal",
            Email = email,
            EmailAddress = email,
            FirstName = firstName,
            FirstNameLower = firstName.ToLowerInvariant(),
            LastName = lastName,
            LastNameLower = lastName.ToLowerInvariant(),
            LoginType = "Google",
            IsActive = true,
            IsVisible = true,
            IsEmailVerify = true,
            IsValidateEmailAddress = true,
            ActiveStatus = "active",
            UploadDate = now
        };

        db.AskpearlsPortalUserLists.Add(portalUser);
        await db.SaveChangesAsync(cancellationToken);

        login = new UserLogin
        {
            UserId = checked((int)portalUser.UserId),
            FirstName = Limit(firstName, 50),
            MailId = email,
            RegistrationDate = DateOnly.FromDateTime(now),
            RegistrationTime = TimeOnly.FromDateTime(now),
            Status = 2,
            LoginType = "Google",
            SocialUserId = googleId,
            SocialUserName = Limit(name, 50)
        };
        db.UserLogins.Add(login);
        await db.SaveChangesAsync(cancellationToken);

        await provisioning.InitializeAsync(portalUser, true, googleAvatarImageUrl, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return (login, true);
    }

    private static string Limit(string value, int max) =>
        value.Length > max ? value[..max] : value;
}
