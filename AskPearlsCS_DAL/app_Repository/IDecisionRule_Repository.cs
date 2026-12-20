using AskPearls.Domain;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
namespace AskPearlsCS_DAL.app_Repository;
public interface IDecisionRule_Repository
{
    Task<List<DecisionRule>> GetActiveByWidgetVersionAsync(string widgetPublicKey, string widgetTokenId, string widgetVersionTokenId, CancellationToken cancellationToken = default);
    Task<List<DecisionRuleGroup>> GetActiveGroupsAsync(string widgetPublicKey, string widgetTokenId, string widgetVersionTokenId, CancellationToken cancellationToken = default);
}
