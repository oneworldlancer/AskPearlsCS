using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AskPearlsCS_DAL.app_Repository;
namespace AskPearlsCS_BLL.app_Service;
public interface IWidgetScoring_Service
{
    Task<ScoringSnapshot> GetDraftAsync(string owner, string publicKey, CancellationToken ct = default);
    Task<ScoringSnapshot> SaveDraftAsync(string owner, string publicKey, string versionToken, string versionNumber, IReadOnlyList<ScoringAllocation> allocations, CancellationToken ct = default);
}
