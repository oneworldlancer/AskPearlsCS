using AskPearlsCS_DOMAIN.app_Service;
using AskPearlsCS_DAL.app_Repository;

namespace AskPearlsCS_BLL.app_Service;

public sealed class WebmasterOperations_Service(WebmasterOperations_Repository repository) : IWebmasterOperations
{
    public Task<WebmasterStatus> GetStatusAsync(CancellationToken ct)=>repository.GetStatusAsync(ct);
    public Task<IReadOnlyList<WebmasterAudit>> GetAuditAsync(int page,CancellationToken ct)=>repository.GetAuditAsync(page,ct);
    public Task<IReadOnlyList<WebmasterUser>> GetUsersAsync(string search,int page,CancellationToken ct)=>repository.GetUsersAsync(search,page,ct);
    public static string Version(WebmasterStatus status)=>WebmasterOperations_Repository.Version(status);
    public Task<bool> ChangeStatusAsync(WebmasterChange change,string actor,CancellationToken ct)
    {
        if(change.Code=="maintenance" && change.EndUtc.HasValue && change.EndUtc.Value<=DateTime.UtcNow)
            throw new ArgumentException("Estimated end must be in the future.");
        return repository.ChangeStatusAsync(change,actor,ct);
    }

    public Task<IReadOnlyList<WebmasterSession>> GetSessionsAsync(long userId,int page,CancellationToken ct)=>repository.GetSessionsAsync(userId,page,ct);
    public Task<IReadOnlyList<WebmasterDraft>> GetDraftsAsync(int page,CancellationToken ct)=>repository.GetDraftsAsync(page,ct);
    public Task CreateDraftAsync(string channel,string subject,string body,string actor,CancellationToken ct)=>repository.CreateDraftAsync(channel,subject,body,actor,ct);
}
