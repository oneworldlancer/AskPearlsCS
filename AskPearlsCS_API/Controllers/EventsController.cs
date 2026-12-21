using System.Text.Json;
using System.Data;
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
        var sessionExists = await db.AskpearlsPortalUserWebsiteWidgetSessionLists.AsNoTracking().AnyAsync(x =>
            x.WidgetSessionTokenId == request.WidgetSessionTokenId && x.WidgetTokenId == widget.WidgetTokenId && x.IsActive == true);
        if (!sessionExists) return NotFound(new { success = false, message = "Active widget session was not found for this widget. Start a session first." });
        // A page load is not an interaction. The public widget emits widget_started
        // when the visitor actually starts the questionnaire. Serialize the first-start
        // check with the event insert so repeated posts do not create more alerts.
        var isStart = string.Equals(request.EventType.Trim(), "widget_started", StringComparison.OrdinalIgnoreCase);
        await using var tx = isStart
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable)
            : null;
        var firstStart = isStart && !await db.AskpearlsPortalUserWebsiteWidgetEventLists.AsNoTracking()
            .AnyAsync(x => x.WidgetTokenId == widget.WidgetTokenId &&
                x.WidgetSessionTokenId == request.WidgetSessionTokenId &&
                x.WidgetEventCode == "widget_started");
        var row = new AskpearlsPortalUserWebsiteWidgetEventList
        {
            OrganizationTokenId = widget.OrganizationTokenId, OwnerUserTokenId = widget.OwnerUserTokenId,
            OwnerMobileNumberTokenId = widget.OwnerMobileNumberTokenId, WebsiteTokenId = widget.WebsiteTokenId,
            WidgetTokenId = widget.WidgetTokenId, WidgetSessionTokenId = request.WidgetSessionTokenId,
            WidgetEventTokenId = Guid.NewGuid().ToString("N"), WidgetEventCode = isStart ? "widget_started" : request.EventType,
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
        if (firstStart && key is not null && !string.IsNullOrWhiteSpace(widget.OwnerUserTokenId))
            await NotificationDelivery.TryCreateAsync(scopes, logger, new(
                widget.OwnerUserTokenId, "NEW_WIDGET_INTERACTION", "activity",
                "New Visitor Interaction", "A visitor started an interaction with your AskPearls widget.",
                WidgetPublicKey: key));
        return Ok(new { success = true, eventId = row.UwebsiteWidgetEventId, eventTokenId = row.WidgetEventTokenId });
    }
}

