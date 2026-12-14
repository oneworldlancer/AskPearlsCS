using System.Data;
using System.Text.Json;
using AskPearlsCS_DAL.DBContext;
using AskPearlsCS_DAL.DBModels;
using Microsoft.EntityFrameworkCore;

namespace AskPearlsCS_DAL.app_Repository;
public sealed class WidgetDecisionUsage_Repository(DBContextModel db) : IWidgetDecisionUsage_Repository
{
    public const string EventCode = "decision.server.completed";
    public async Task<(string Code, string? ResultJson)> RecordAsync(string key, string sessionToken,
        string versionToken, string requestHash, string resultJson, CancellationToken ct = default)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var widget = await db.AskpearlsPortalUserWebsiteWidgetLists.AsNoTracking()
            .FirstOrDefaultAsync(x => x.WidgetPublicKey == key && x.WidgetStatusCode == "published"
                && x.IsActive == true && x.IsVisible == true, ct);
        if (widget is null || string.IsNullOrWhiteSpace(widget.OwnerUserTokenId)) return ("INVALID_SESSION", null);
        var version = await db.AskpearlsPortalUserWebsiteWidgetVersionLists.AsNoTracking()
            .AnyAsync(x => x.WidgetTokenId == widget.WidgetTokenId && x.WidgetVersionNumber == widget.WidgetPublishedVersion
                && x.WidgetVersionTokenId == versionToken, ct);
        if (!version) return ("INVALID_SESSION", null);
        var session = await db.AskpearlsPortalUserWebsiteWidgetSessionLists.AsNoTracking()
            .FirstOrDefaultAsync(x => x.WidgetSessionTokenId == sessionToken && x.WidgetTokenId == widget.WidgetTokenId
                && x.OwnerUserTokenId == widget.OwnerUserTokenId && x.WidgetVersionTokenId == versionToken
                && x.IsActive == true && x.IsVisible == true, ct);
        if (session is null) return ("INVALID_SESSION", null);
        var previous = await db.AskpearlsPortalUserWebsiteWidgetEventLists.AsNoTracking()
            .FirstOrDefaultAsync(x => x.WidgetSessionTokenId == sessionToken && x.WidgetTokenId == widget.WidgetTokenId
                && x.OwnerUserTokenId == widget.OwnerUserTokenId && x.WidgetEventCode == EventCode, ct);
        if (previous is not null)
        {
            using var payload = JsonDocument.Parse(previous.WidgetEventPayloadJson!);
            if (payload.RootElement.GetProperty("hash").GetString() != requestHash) return ("DECISION_ALREADY_COMPLETED", null);
            return ("OK", payload.RootElement.GetProperty("result").GetString());
        }
        var quota = await new Subscription_Repository(db).CheckEntitlementAsync(widget.OwnerUserTokenId, "decisions_monthly", ct);
        if (!quota.Allowed) return ("PLAN_DECISION_LIMIT_REACHED", null);
        var now = DateTime.UtcNow;
        db.AskpearlsPortalUserWebsiteWidgetEventLists.Add(new AskpearlsPortalUserWebsiteWidgetEventList
        {
            RowViewTokenId = Guid.NewGuid(), AccountType = widget.AccountType,
            OrganizationTokenId = widget.OrganizationTokenId, OwnerUserTokenId = widget.OwnerUserTokenId,
            OwnerMobileNumberTokenId = widget.OwnerMobileNumberTokenId, WebsiteTokenId = widget.WebsiteTokenId,
            WidgetTokenId = widget.WidgetTokenId, WidgetSessionTokenId = sessionToken,
            WidgetEventTokenId = Guid.NewGuid().ToString("N"), WidgetEventCode = EventCode,
            WidgetEventType = "completed", WidgetEventPayloadJson = JsonSerializer.Serialize(new { hash = requestHash, result = resultJson }),
            WidgetPublishedVersion = widget.WidgetPublishedVersion, IsNew = true, IsActive = true, IsVisible = true,
            CreatedAtUtc = now, UpdatedAtUtc = now
        });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return ("OK", resultJson);
    }
}
