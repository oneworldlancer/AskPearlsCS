using System.Data;
using AskPearlsCS_DAL.DBContext;
using AskPearlsCS_DAL.DBModels;
using Microsoft.EntityFrameworkCore;

namespace AskPearlsCS_DAL.app_Repository;

public sealed class WidgetSession_Repository(DBContextModel db) : IWidgetSession_Repository
{
    public async Task<WidgetSessionStartResult> StartAsync(string publicKey, CancellationToken ct = default)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var widget = await db.AskpearlsPortalUserWebsiteWidgetLists.AsNoTracking()
            .FirstOrDefaultAsync(x => x.WidgetPublicKey == publicKey &&
                x.WidgetStatusCode == "published" && x.IsVisible == true && x.IsActive == true, ct);
        if (widget is null)
            return new(404, new { success = false, message = "Widget was not found." });
        var owner = widget.OwnerUserTokenId;
        if (string.IsNullOrWhiteSpace(owner))
            return new(409, new { success = false, message = "Widget is unavailable." });
        var version = await db.AskpearlsPortalUserWebsiteWidgetVersionLists.AsNoTracking()
            .FirstOrDefaultAsync(x => x.WidgetTokenId == widget.WidgetTokenId &&
                x.WidgetVersionNumber == widget.WidgetPublishedVersion && x.WidgetVersionTokenId != null, ct);
        if (version is null)
            return new(409, new { success = false, message = "The widget has no matching published version." });
        var quota = await new Subscription_Repository(db).CheckEntitlementAsync(owner, "sessions_monthly", ct);
        if (!quota.Allowed)
            return new(409, new { success = false, code = "PLAN_SESSION_LIMIT_REACHED",
                message = "This assistant is temporarily unavailable. Please try again later." });
        var token = Guid.NewGuid().ToString("N");
        var now = DateTime.UtcNow;
        db.AskpearlsPortalUserWebsiteWidgetSessionLists.Add(new AskpearlsPortalUserWebsiteWidgetSessionList
        {
            RowViewTokenId = Guid.NewGuid(),
            AccountType = widget.AccountType,
            OrganizationTokenId = widget.OrganizationTokenId,
            OwnerUserTokenId = owner,
            OwnerMobileNumberTokenId = widget.OwnerMobileNumberTokenId,
            WebsiteTokenId = widget.WebsiteTokenId,
            WidgetTokenId = widget.WidgetTokenId,
            WidgetVersionTokenId = version.WidgetVersionTokenId,
            SessionTokenId = token,
            WidgetSessionTokenId = token,
            IsGuest = true, IsActive = true, IsVisible = true,
            CreatedAtUtc = now, UpdatedAtUtc = now
        });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(200, new { success = true, widgetSessionTokenId = token });
    }
}
