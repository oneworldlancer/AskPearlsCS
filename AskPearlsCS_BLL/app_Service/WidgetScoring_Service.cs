using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AskPearlsCS_DAL.app_Repository;
namespace AskPearlsCS_BLL.app_Service;
public sealed class WidgetScoring_Service(IWidgetScoring_Repository repository) : IWidgetScoring_Service
{
    public Task<ScoringSnapshot> GetDraftAsync(string owner, string publicKey, CancellationToken ct = default) => repository.GetDraftAsync(owner, publicKey, ct);
    public Task<ScoringSnapshot> SaveDraftAsync(string owner, string publicKey, string versionToken, string versionNumber, IReadOnlyList<ScoringAllocation> allocations, CancellationToken ct = default) => repository.SaveDraftAsync(owner, publicKey, versionToken, versionNumber, allocations, ct);
}
