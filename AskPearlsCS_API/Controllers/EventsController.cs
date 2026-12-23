using System.Text.Json;
using System.Data;
using System.Security.Cryptography;
using System.Text;
using AskPearlsCS_BLL.app_Service;
using AskPearlsCS_DOMAIN.app_ContractsManager;
using AskPearlsCS_DAL.DBContext;
using AskPearlsCS_DAL.DBModels;
using AskPearlsCS_DAL.app_Repository;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.EntityFrameworkCore;
namespace AskPearlsCS_API.Controllers;
public record EventRequest(string PublicKey, string WidgetSessionTokenId, string EventType, object Payload);
[ApiController]
[Route("api/events")]
public class EventsController(DBContextModel db, IServiceScopeFactory scopes, ILogger<EventsController> logger) : ControllerBase
{
    private sealed record ActivityNotice(string Code, string Title, string Message, bool RequiresDecision);
    // Exact telemetry codes sent by the public CDN widget. Keep the existing
    // navigation registry codes instead of introducing a second route map.
    private static ActivityNotice? NoticeFor(string eventCode) => eventCode switch
    {
        "widget_started" => new("NEW_WIDGET_INTERACTION", "New Visitor Interaction",
            "A visitor started an interaction with your AskPearls widget.", false),
        "decision.completed" => new("SESSION_COMPLETED", "Questionnaire Completed",
            "A visitor completed the questionnaire on your AskPearls widget.", true),
        "recommendation_displayed" => new("RECOMMENDATION_DISPLAYED", "Recommendations Served",
            "A recommendation was displayed to a visitor on your AskPearls widget.", true),
        "recommendation_clicked" => new("RECOMMENDATION_CLICKED", "Recommendation CTA Clicked",
            "A visitor clicked a recommendation call-to-action on your AskPearls widget.", true),
        _ => null
    };

    [WidgetRuntimeDomain]
    [HttpPost]
    public async Task<IActionResult> Post([FromBody] EventRequest request)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.PublicKey) ||
            string.IsNullOrWhiteSpace(request.WidgetSessionTokenId) || string.IsNullOrWhiteSpace(request.EventType))
            return BadRequest(new { success = false, message = "PublicKey, WidgetSessionTokenId, and EventType are required." });
        if (string.Equals(request.EventType.Trim(), WidgetDecisionUsage_Repository.EventCode, StringComparison.OrdinalIgnoreCase))
            return BadRequest(new { success = false, message = "Reserved server event." });
        var widget = await db.AskpearlsPortalUserWebsiteWidgetLists.AsNoTracking().FirstOrDefaultAsync(x =>
            x.WidgetPublicKey == request.PublicKey && x.WidgetStatusCode == "published" && x.IsVisible == true);
        if (widget is null) return NotFound(new { success = false, message = "Widget was not found." });
        var session = await db.AskpearlsPortalUserWebsiteWidgetSessionLists.AsNoTracking().FirstOrDefaultAsync(x =>
            x.WidgetSessionTokenId == request.WidgetSessionTokenId && x.WidgetTokenId == widget.WidgetTokenId &&
            x.OwnerUserTokenId == widget.OwnerUserTokenId && x.IsActive == true);
        if (session is null) return NotFound(new { success = false, message = "Active widget session was not found for this widget. Start a session first." });

        var eventCode = request.EventType.Trim().ToLowerInvariant();
        var notice = NoticeFor(eventCode);
        var sessionToken = session.WidgetSessionTokenId;
        // A per-session SQL Server application lock prevents concurrent telemetry
        // requests from both deciding that an event is the first of its kind.
        // Other analytics events retain their existing behavior.
        await using var tx = notice is not null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted)
            : null;
        bool firstEvent = false;
        if (notice is not null)
        {
            var resource = "AskPearls.Activity." + Convert.ToHexString(SHA256.HashData(
                Encoding.UTF8.GetBytes($"{widget.WidgetTokenId}|{sessionToken}")));
            await db.Database.ExecuteSqlInterpolatedAsync($@"
                DECLARE @lockResult int;
                EXEC @lockResult = sys.sp_getapplock
                    @Resource = {resource}, @LockMode = 'Exclusive',
                    @LockOwner = 'Transaction', @LockTimeout = 5000;
                IF @lockResult < 0
                    THROW 51000, 'Could not lock widget activity session.', 1;");

            var events = db.AskpearlsPortalUserWebsiteWidgetEventLists.AsNoTracking().Where(x =>
                x.WidgetTokenId == widget.WidgetTokenId && x.WidgetSessionTokenId == sessionToken &&
                x.OwnerUserTokenId == widget.OwnerUserTokenId);
            if (notice.RequiresDecision)
            {
                // The client may report a display or click only after the decision
                // is successfully recorded by the metered server-side evaluator.
                // Do not trust posted answers, scores or recipient IDs.
                var completedAt = await events
                    .Where(x => x.WidgetEventCode == WidgetDecisionUsage_Repository.EventCode)
                    .Select(x => x.CreatedAtUtc)
                    .FirstOrDefaultAsync();
                if (completedAt.HasValue)
                    firstEvent = !await events.AnyAsync(x => x.WidgetEventCode == eventCode &&
                        x.CreatedAtUtc >= completedAt.Value);
            }
            else
                firstEvent = !await events.AnyAsync(x => x.WidgetEventCode == eventCode);
        }
        var row = new AskpearlsPortalUserWebsiteWidgetEventList
        {
            OrganizationTokenId = widget.OrganizationTokenId, OwnerUserTokenId = widget.OwnerUserTokenId,
            OwnerMobileNumberTokenId = widget.OwnerMobileNumberTokenId, WebsiteTokenId = widget.WebsiteTokenId,
            WidgetTokenId = widget.WidgetTokenId, WidgetSessionTokenId = sessionToken,
            WidgetEventTokenId = Guid.NewGuid().ToString("N"), WidgetEventCode = notice is not null ? eventCode : request.EventType,
            WidgetEventType = request.EventType, WidgetEventPayloadJson = JsonSerializer.Serialize(request.Payload),
            UserAgent = Request.Headers["User-Agent"].ToString(), Ipaddress = HttpContext.Connection.RemoteIpAddress?.ToString(),
            ReferrerUrl = Request.Headers["Referer"].ToString(), WidgetStatus = widget.WidgetStatusCode ?? widget.WidgetStatus,
            WidgetPublishedVersion = widget.WidgetPublishedVersion, IsNew = true, IsActive = true, IsVisible = true,
            CreatedAtUtc = DateTime.UtcNow
        };
        db.AskpearlsPortalUserWebsiteWidgetEventLists.Add(row);
        await db.SaveChangesAsync();
        if (tx is not null) await tx.CommitAsync();
        var key = NotificationWidgetKey.Normalize(widget.WidgetPublicKey);
        if (firstEvent && notice is not null && key is not null && !string.IsNullOrWhiteSpace(widget.OwnerUserTokenId))
            await NotificationDelivery.TryCreateAsync(scopes, logger, new(
                widget.OwnerUserTokenId, notice.Code, "activity",
                notice.Title, notice.Message,
                WidgetPublicKey: key));
        return Ok(new { success = true, eventId = row.UwebsiteWidgetEventId, eventTokenId = row.WidgetEventTokenId });
    }
}

