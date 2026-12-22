namespace AskPearlsCS_DOMAIN.app_Service;

public sealed record WebmasterStatus(string Code, string? Title, string? Message,
    DateTime? StartUtc, DateTime? EndUtc, DateTime UpdatedUtc);
public sealed record WebmasterChange(string Code, string? Title, string? Message, DateTime? EndUtc, string Version);
public sealed record WebmasterAudit(long Id, string PreviousCode, string NewCode, DateTime ChangedUtc);
public sealed record WebmasterUser(long Id, string? UserName, string? Email, string? FirstName, string? LastName, bool? IsActive);
public sealed record WebmasterSession(long Id, DateTime? Login, DateTime? Logout, DateTime? UpdatedUtc, bool? IsActive);
public sealed record WebmasterDraft(long Id, string Channel, string Subject, string Body, DateTime CreatedUtc);
public interface IWebmasterOperations
{
    Task<WebmasterStatus> GetStatusAsync(CancellationToken ct);
    Task<bool> ChangeStatusAsync(WebmasterChange change, string actor, CancellationToken ct);
    Task<IReadOnlyList<WebmasterAudit>> GetAuditAsync(int page,CancellationToken ct);
    Task<IReadOnlyList<WebmasterUser>> GetUsersAsync(string search, int page, CancellationToken ct);
    Task<IReadOnlyList<WebmasterSession>> GetSessionsAsync(long userId,int page,CancellationToken ct);
    Task<IReadOnlyList<WebmasterDraft>> GetDraftsAsync(int page,CancellationToken ct);
    Task CreateDraftAsync(string channel,string subject,string body,string actor,CancellationToken ct);
}
