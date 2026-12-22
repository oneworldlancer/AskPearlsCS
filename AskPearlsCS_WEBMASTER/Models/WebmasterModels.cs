using System.ComponentModel.DataAnnotations;
using AskPearlsCS_DOMAIN.app_Service;
namespace AskPearlsCS_WEBMASTER.Models;
public sealed class StatusEdit
{
    [Required,RegularExpression("active|maintenance")] public string Code {get;set;}="active";
    [StringLength(200)] public string? Title {get;set;}
    [StringLength(4000)] public string? Message {get;set;}
    public DateTime? EndUtc {get;set;}
    [Required,StringLength(64,MinimumLength=64)] public string Version {get;set;}="";
    public bool Confirm {get;set;}
}
public sealed record StatusPage(WebmasterStatus Current,StatusEdit Edit,int Page,IReadOnlyList<WebmasterAudit> Audit);
public sealed record UsersPage(string Search,int Page,IReadOnlyList<WebmasterUser> Rows);

public sealed record SessionsPage(long UserId,int Page,IReadOnlyList<WebmasterSession> Rows);
public sealed class DraftEdit
{
    [Required,RegularExpression("broadcast|message|email|newsletter")] public string Channel {get;set;}="broadcast";
    [Required,StringLength(200)] public string Subject {get;set;}="";
    [Required,StringLength(8000)] public string Body {get;set;}="";
}
public sealed record DraftsPage(DraftEdit Edit,int Page,IReadOnlyList<WebmasterDraft> Rows);
