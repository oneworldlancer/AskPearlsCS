using System.Data;
using System.Text.Json;
using AskPearlsCS_DAL.DBContext;
using AskPearlsCS_DAL.DBModels;
using AskPearlsCS_DOMAIN.app_Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace AskPearlsCS_DAL.app_Repository;

public sealed class AccountProvisioning_Repository(DBContextModel db) : IAccountProvisioning_Repository
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task InitializeAsync(AskpearlsPortalUserList user, bool isNewUser, string? googleAvatarImageUrl, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is not { } tx ||
            tx.GetDbTransaction().IsolationLevel != IsolationLevel.Serializable)
            throw new InvalidOperationException("Account initialization requires a serializable transaction.");

        var owner = user.OwnerUserTokenId;
        if (string.IsNullOrWhiteSpace(owner) || owner.Trim() == "0" ||
            user.IsActive == false || user.IsVisible == false)
            throw new InvalidOperationException("Account is not eligible for initialization.");

        var now = DateTime.UtcNow;
        var accounts = db.AskpearlsPortalUserAccountLists.Where(x => x.OwnerUserTokenId == owner);
        // A disabled/historical account is not replaced with a new enabled one.
        if (!await accounts.AnyAsync(ct))
        {
            db.AskpearlsPortalUserAccountLists.Add(new AskpearlsPortalUserAccountList
            {
                RowViewTokenId = Guid.NewGuid(),
                RowDataTokenId = Guid.NewGuid().ToString("N"),
                OwnerUserTokenId = owner,
                AccountType = "personal",
                AccountIsEnable = true,
                AccountIsVisible = true,
                IsPersonal = true,
                IsDating = false,
                IsBusiness = false,
                IsActive = true,
                IsVisible = true,
                ActiveStatus = "active",
                UploadDate = now
            });
        }

        var profiles = db.AskpearlsPortalUserProfileLists.Where(x => x.OwnerUserTokenId == owner);
        var organizations = db.AskpearlsPortalUserOrganizationLists.Where(x => x.OwnerUserTokenId == owner);
        var createProfile = !await profiles.AnyAsync(ct);
        var createOrganization = !await organizations.AnyAsync(ct);

        // Reuse the existing compatibility reader so legacy JSON values are
        // not masked by an empty authoritative row during a repair.
        var existing = !isNewUser && (createProfile || createOrganization)
            ? (await new AccountSettings_Repository(db).GetAsync(owner, ct))?.Settings
            : null;

        AskpearlsPortalUserProfileList? initializedProfile = null;
        if (createProfile)
        {
            var occupation = AppInputValueHelper.ToDatabaseValue(existing?.JobTitle);
            var bio = AppInputValueHelper.ToDatabaseValue(existing?.Bio);
            initializedProfile = new AskpearlsPortalUserProfileList
            {
                RowViewTokenId = Guid.NewGuid(),
                RowDataTokenId = Guid.NewGuid().ToString("N"),
                OwnerUserTokenId = owner,
                Occupation = occupation,
                AboutMe = bio,
                IsActive = true,
                IsVisible = true,
                IsDisplayToken = true,
                UploadDate = now
            };
            db.AskpearlsPortalUserProfileLists.Add(initializedProfile);
            await AddSettingIfMissingAsync(owner, "profile", new
            {
                FirstName = AppInputValueHelper.ToDatabaseValue(user.FirstName),
                LastName = AppInputValueHelper.ToDatabaseValue(user.LastName),
                JobTitle = occupation,
                Bio = bio
            }, now, ct);
        }

        if (createOrganization)
        {
            var name = AppInputValueHelper.Clean(existing?.CompanyName);
            if (name.Length == 0) name = "My Workspace";
            var logo = AppInputValueHelper.ToDatabaseValue(existing?.OrganizationLogoUrl);
            db.AskpearlsPortalUserOrganizationLists.Add(new AskpearlsPortalUserOrganizationList
            {
                RowViewTokenId = Guid.NewGuid(),
                RowDataTokenId = Guid.NewGuid().ToString("N"),
                OwnerUserTokenId = owner,
                OrganizationTokenId = Guid.NewGuid().ToString("N"),
                OrganizationName = name,
                OrganizationLogoUrl = logo,
                OrganizationWebsiteUrl = "0",
                OrganizationIndustry = "0",
                OrganizationSize = "0",
                AccountType = "portal",
                ActiveStatus = "active",
                IsActive = true,
                IsVisible = true,
                UploadDate = now
            });
            await AddSettingIfMissingAsync(owner, "organization", new
            {
                OrganizationName = name,
                OrganizationLogoUrl = logo
            }, now, ct);
        }

        var notifications = new Notification_Repository(db);
        // The existing reader preserves legacy Boolean preferences and uses
        // the shared NotificationPreferencesDto defaults for a new user.
        var preferences = await notifications.GetPreferencesAsync(owner, ct);
        await AddSettingIfMissingAsync(owner, "notifications", preferences, now, ct);

        await db.SaveChangesAsync(ct);

        // The existing Profile save path explicitly writes these legacy
        // columns because their scaffolded EF update behavior is unreliable.
        if (initializedProfile is not null)
        {
            var occupation = AppInputValueHelper.ToDatabaseValue(existing?.JobTitle);
            var bio = AppInputValueHelper.ToDatabaseValue(existing?.Bio);
            var affected = await db.Database.ExecuteSqlInterpolatedAsync($@"
                UPDATE dbo.ASKPEARLS_PORTAL_USER_PROFILE_LIST
                   SET Occupation = {occupation}, AboutMe = {bio}
                 WHERE UProfileID = {initializedProfile.UprofileId}
                   AND OwnerUserTokenID = {owner}
                   AND (IsActive IS NULL OR IsActive = 1)", ct);
            if (affected != 1)
                throw new InvalidOperationException("Initial profile update did not affect exactly one row.");

            var persisted = await db.AskpearlsPortalUserProfileLists.AsNoTracking()
                .Where(x => x.UprofileId == initializedProfile.UprofileId && x.OwnerUserTokenId == owner)
                .Select(x => new { x.Occupation, x.AboutMe }).SingleAsync(ct);
            if (persisted.Occupation != occupation || persisted.AboutMe != bio)
                throw new InvalidOperationException("Initial profile verification failed.");
        }

        // Store the optional provider picture in the existing avatar table.
        await GoogleAvatar_Repository.SyncAsync(db, owner, googleAvatarImageUrl, now, ct);

        // Same implementation used by the standalone ensure-free endpoint.
        // It must not open a nested transaction and never overwrites history.
        await new Subscription_Repository(db).EnsureFreeWithinTransactionAsync(owner, ct);

        // A welcome notice is a new-registration event, not a login event.
        if (isNewUser)
        {
            await notifications.CreateAsync(new(
                owner, "ACCOUNT_CREATED", "account", "Welcome to AskPearls",
                "Your account has been created successfully. You're ready to build your first DecisionOS widget.",
                "/dashboard"), ct);
        }
    }

    private async Task AddSettingIfMissingAsync<T>(
        string owner, string section, T value, DateTime now, CancellationToken ct)
    {
        var category = "decisionos.account." + section;
        var code = category + "." + owner;
        // Preserve even inactive/historical records; never reset a preference.
        if (await db.AskpearlsPortalUserSettingLists.AnyAsync(x =>
            x.SettingCode == code &&
            (x.OwnerUserTokenId == owner || x.OwnerUserTokenId == null || x.OwnerUserTokenId == "0"), ct))
            return;

        db.AskpearlsPortalUserSettingLists.Add(new AskpearlsPortalUserSettingList
        {
            RowViewTokenId = Guid.NewGuid(),
            RowDataTokenId = "0",
            OwnerUserTokenId = owner,
            SettingCode = code,
            SettingCategory = category,
            SettingType = "json",
            SettingText = section == "notifications"
                ? "AskPearls notification preferences" : "AskPearls " + section + " settings",
            SettingValue = JsonSerializer.Serialize(value, JsonOptions),
            IsActive = true,
            UploadDate = now
        });
    }
}
