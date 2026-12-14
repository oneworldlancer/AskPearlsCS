using System.Text.Json;
using AskPearlsCS_DAL.DBContext;
using AskPearlsCS_DAL.DBModels;
using AskPearlsCS_DAL.app_Repository;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
namespace AskPearlsCS_API.Controllers;
public record EventRequest(string PublicKey, string WidgetSessionTokenId, string EventType, object Payload);
[ApiController]
[Route("api/events")]
public class EventsController(DBContextModel db) : ControllerBase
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
        var row = new AskpearlsPortalUserWebsiteWidgetEventList
        {
            OrganizationTokenId = widget.OrganizationTokenId, OwnerUserTokenId = widget.OwnerUserTokenId,
            OwnerMobileNumberTokenId = widget.OwnerMobileNumberTokenId, WebsiteTokenId = widget.WebsiteTokenId,
            WidgetTokenId = widget.WidgetTokenId, WidgetSessionTokenId = request.WidgetSessionTokenId,
            WidgetEventTokenId = Guid.NewGuid().ToString("N"), WidgetEventCode = request.EventType,
            WidgetEventType = request.EventType, WidgetEventPayloadJson = JsonSerializer.Serialize(request.Payload),
            UserAgent = Request.Headers["User-Agent"].ToString(), Ipaddress = HttpContext.Connection.RemoteIpAddress?.ToString(),
            ReferrerUrl = Request.Headers["Referer"].ToString(), WidgetStatus = widget.WidgetStatusCode ?? widget.WidgetStatus,
            WidgetPublishedVersion = widget.WidgetPublishedVersion, IsNew = true, IsActive = true, IsVisible = true,
            CreatedAtUtc = DateTime.UtcNow
        };
        db.AskpearlsPortalUserWebsiteWidgetEventLists.Add(row);
        await db.SaveChangesAsync();
        return Ok(new { success = true, eventId = row.UwebsiteWidgetEventId, eventTokenId = row.WidgetEventTokenId });
    }
}
