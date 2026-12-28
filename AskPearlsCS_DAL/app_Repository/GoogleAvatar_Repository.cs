using System;
using System.Data;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AskPearlsCS_DAL.DBContext;
using AskPearlsCS_DAL.DBModels;
using AskPearlsCS_DOMAIN.app_Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace AskPearlsCS_DAL.app_Repository;

/// <summary>Google-managed personal avatar. Never modifies legacy or custom images.</summary>
internal static class GoogleAvatar_Repository
{
    internal const string ProviderCode = "askpearls.google.avatar";
    internal const string ProviderType = "google";

    // Include disabled records in the lookup so a later sign-in cannot
    // silently reactivate a hidden/disabled avatar or insert its replacement.
    private static IQueryable<AskpearlsPortalUserAvatarImageList> ForOwner(
        DBContextModel db, string owner) =>
        db.AskpearlsPortalUserAvatarImageLists.Where(x =>
            x.OwnerUserTokenId == owner &&
            x.AccountType == "personal" &&
            x.ImageCode == ProviderCode &&
            x.ImageType == ProviderType);

    internal static async Task SyncAsync(
        DBContextModel db, string owner, string? picture, DateTime now, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is not { } tx ||
            tx.GetDbTransaction().IsolationLevel != IsolationLevel.Serializable)
            throw new InvalidOperationException("Google avatar sync requires the provisioning transaction.");

        var url = GoogleAvatarUrl.Normalize(picture);
        if (url is null) return;

        // One managed row per owner in the serializable provisioning flow.
        // Existing duplicates are not deleted; the latest managed row wins.
        var avatar = await ForOwner(db, owner)
            .OrderByDescending(x => x.UavatarImageId)
            .FirstOrDefaultAsync(ct);
        if (avatar is not null)
        {
            if (avatar.IsActive != true || avatar.IsVisible != true ||
                avatar.IsProfile != true || avatar.IsAvatar != true ||
                avatar.IsPersonalAvatar != true || avatar.IsPersonal != true ||
                avatar.IsTemp == true || avatar.IsDating == true || avatar.IsDatingAvatar == true)
                return;

            if (avatar.ImageUrl == url) return;
            avatar.ImageUrl = url;
        }
        else
        {
            db.AskpearlsPortalUserAvatarImageLists.Add(new AskpearlsPortalUserAvatarImageList
            {
                RowViewTokenId = Guid.NewGuid(),
                RowDataTokenId = Guid.NewGuid().ToString("N"),
                ImageTokenId = Guid.NewGuid().ToString("N"),
                AccountType = "personal",
                OwnerUserTokenId = owner,
                ImageCode = ProviderCode,
                ImageType = ProviderType,
                ImageTitle = "Google profile photo",
                ImageUrl = url,
                IsProfile = true,
                IsAvatar = true,
                IsPersonalAvatar = true,
                IsPersonal = true,
                IsVisible = true,
                IsActive = true,
                IsDating = false,
                IsDatingAvatar = false,
                IsGallery = false,
                IsRecent = false,
                IsTemp = false,
                IsUpload = false,
                IsSystemUser = false,
                UploadDate = now,
                UploadDay = now.Day,
                UploadMonth = now.Month,
                UploadYear = now.Year
            });
        }

        await db.SaveChangesAsync(ct);
    }

    internal static async Task<string?> GetUrlAsync(DBContextModel db, string owner, CancellationToken ct)
    {
        // Project only the fields needed for the portal — do not load picture blobs.
        var avatar = await ForOwner(db, owner).AsNoTracking()
            .OrderByDescending(x => x.UavatarImageId)
            .Select(x => new
            {
                x.ImageUrl, x.IsActive, x.IsVisible, x.IsProfile, x.IsAvatar,
                x.IsPersonalAvatar, x.IsPersonal, x.IsTemp, x.IsDating, x.IsDatingAvatar
            })
            .FirstOrDefaultAsync(ct);
        if (avatar is null || avatar.IsActive != true || avatar.IsVisible != true ||
            avatar.IsProfile != true || avatar.IsAvatar != true ||
            avatar.IsPersonalAvatar != true || avatar.IsPersonal != true ||
            avatar.IsTemp == true || avatar.IsDating == true || avatar.IsDatingAvatar == true)
            return null;

        return GoogleAvatarUrl.Normalize(avatar.ImageUrl);
    }
}
