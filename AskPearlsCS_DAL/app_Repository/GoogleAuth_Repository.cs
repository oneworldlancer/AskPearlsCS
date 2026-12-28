using System.Data;
using AskPearlsCS_DAL.DBContext;
using AskPearlsCS_DAL.DBModels;
using Microsoft.EntityFrameworkCore;

namespace AskPearlsCS_DAL.app_Repository;

public sealed class GoogleAuth_Repository(
    DBContextModel db, IAccountProvisioning_Repository provisioning) : IGoogleAuth_Repository
{
    public async Task<(long UserId, string Email, string? FirstName, bool IsNewUser)?> ProvisionGoogleUserAsync(
        string googleId, string email, string name, string? givenName, string? familyName, bool emailIsAuthoritative, string? googleAvatarImageUrl,
        CancellationToken cancellationToken)
    {
        // Both lookup and insertion occur under the same transaction so
        // concurrent first callbacks cannot silently create duplicate users.
        await using var transaction = await db.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);

        // Include conflicting/inactive personal rows rather than skipping them.
        var matches = await db.AskpearlsPortalUserLoginLists
            .Where(x => x.AccountType == "personal" &&
                (x.MailId == email || x.SocialUserId == googleId))
            .Take(2).ToListAsync(cancellationToken);
        if (matches.Count > 1) return null;
        var login = matches.SingleOrDefault();

        if (login is not null)
        {
            if (login.IsActive != true || login.IsVisible != true || login.Status != 2 ||
                !string.Equals(login.LoginType, "Google", StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(login.MailId.Trim(), email, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(login.SocialUserId, googleId, StringComparison.Ordinal) ||
                string.IsNullOrWhiteSpace(login.OwnerUserTokenId) || login.OwnerUserTokenId.Trim() == "0")
                return null;

            var owners = await db.AskpearlsPortalUserLists
                .Where(x => x.OwnerUserTokenId == login.OwnerUserTokenId)
                .Take(2).ToListAsync(cancellationToken);
            if (owners.Count != 1) return null;
            var user = owners[0];
            if (user.IsActive == false || user.IsVisible == false ||
                !string.Equals(user.EmailAddress?.Trim(), email, StringComparison.OrdinalIgnoreCase))
                return null;

            // Reject ambiguous or conflicting application identities.
            if (await db.AskpearlsPortalUserLists.AnyAsync(x =>
                x.UserId != user.UserId && (x.EmailAddress == email || x.Email == email), cancellationToken) ||
                await db.AskpearlsPortalUserLoginLists.AnyAsync(x =>
                x.UserLoginId != login.UserLoginId && x.AccountType == "personal" &&
                x.OwnerUserTokenId == login.OwnerUserTokenId, cancellationToken))
                return null;

            await provisioning.InitializeAsync(user, false, googleAvatarImageUrl, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return (user.UserId, login.MailId, user.FirstName, false);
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

        login = new AskpearlsPortalUserLoginList
        {
            RowViewTokenId = Guid.NewGuid(),
            RowDataTokenId = Guid.NewGuid().ToString("N"),
            OwnerUserTokenId = portalUser.OwnerUserTokenId,
            AccountType = "personal",
            IsActive = true,
            IsVisible = true,
            IsDeviceOnRegister = false,
            UploadDate = now,
            FirstName = firstName,
            MailId = email,
            RegistrationDate = DateOnly.FromDateTime(now),
            RegistrationTime = TimeOnly.FromDateTime(now),
            Status = 2,
            LoginType = "Google",
            SocialUserId = googleId,
            SocialUserName = Limit(name, 50)
        };
        db.AskpearlsPortalUserLoginLists.Add(login);
        await db.SaveChangesAsync(cancellationToken);

        await provisioning.InitializeAsync(portalUser, true, googleAvatarImageUrl, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return (portalUser.UserId, login.MailId, portalUser.FirstName, true);
    }

    private static string Limit(string value, int max) =>
        value.Length > max ? value[..max] : value;
}
