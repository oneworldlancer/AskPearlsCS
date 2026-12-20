using AskPearls.Domain;
using AskPearlsCS_DAL.app_Mapper;
using AskPearlsCS_DAL.DBContext;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
namespace AskPearlsCS_DAL.app_Repository;
public class DecisionRule_Repository : IDecisionRule_Repository
{
    private readonly DBContextModel _context;
    public DecisionRule_Repository(DBContextModel context) => _context = context;
    public async Task<List<DecisionRule>> GetActiveByWidgetVersionAsync(string widgetPublicKey, string widgetTokenId, string widgetVersionTokenId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(widgetPublicKey) || string.IsNullOrWhiteSpace(widgetTokenId) || string.IsNullOrWhiteSpace(widgetVersionTokenId)) return new();
        var rows = await _context.AskpearlsPortalUserWebsiteWidgetDecisionRuleLists.AsNoTracking()
            .Where(x => x.WidgetPublicKey == widgetPublicKey && x.WidgetTokenId == widgetTokenId && x.WidgetVersionTokenId == widgetVersionTokenId && x.IsActive == true && x.IsVisible == true && x.DecisionRuleScore != null && x.RecommendationKey != null && x.WidgetQuestionKey != null && x.WidgetAnswerKey != null)
            .OrderBy(x => x.WidgetQuestionKey).ThenBy(x => x.WidgetAnswerKey).ThenBy(x => x.RecommendationKey).ToListAsync(cancellationToken);
        return rows.Select(DecisionRule_Mapper.ToDomain).ToList();
    }
    public async Task<List<DecisionRuleGroup>> GetActiveGroupsAsync(string widgetPublicKey, string widgetTokenId, string widgetVersionTokenId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(widgetPublicKey) || string.IsNullOrWhiteSpace(widgetTokenId) || string.IsNullOrWhiteSpace(widgetVersionTokenId)) return new();
        var rows = await _context.AskpearlsPortalUserWebsiteWidgetDecisionRuleLists.AsNoTracking()
            .Where(x => x.WidgetPublicKey == widgetPublicKey && x.WidgetTokenId == widgetTokenId && x.WidgetVersionTokenId == widgetVersionTokenId && x.IsVisible == true).ToListAsync(cancellationToken);
        var result = new List<DecisionRuleGroup>();
        foreach (var group in rows.Where(x => !string.IsNullOrWhiteSpace(x.DecisionRuleTokenId)).GroupBy(x => x.DecisionRuleTokenId!, StringComparer.OrdinalIgnoreCase))
        {
            var first = group.First();
            var logic = first.DecisionRuleType?.Trim().ToLowerInvariant();
            if (logic != "all" && logic != "any") continue;
            if (string.IsNullOrWhiteSpace(first.RecommendationKey) || group.Any(x => x.IsActive != true || string.IsNullOrWhiteSpace(x.WidgetQuestionKey) || string.IsNullOrWhiteSpace(x.WidgetAnswerKey) || !string.Equals(x.RecommendationKey, first.RecommendationKey, StringComparison.OrdinalIgnoreCase) || !string.Equals(x.DecisionRuleType, first.DecisionRuleType, StringComparison.OrdinalIgnoreCase) || x.DecisionRuleReason != first.DecisionRuleReason || x.DecisionRuleValue != first.DecisionRuleValue)) continue;
            var priority = 1;
            try { using var json = JsonDocument.Parse(first.DecisionRuleValue ?? "{}"); if (json.RootElement.ValueKind == JsonValueKind.Object && json.RootElement.TryGetProperty("priority", out var p) && p.ValueKind == JsonValueKind.Number && p.TryGetInt32(out var n) && n >= 1 && n <= 999) priority = n; } catch (JsonException) { }
            result.Add(new(first.RecommendationKey!, logic, priority, first.DecisionRuleReason, group.Select(x => new DecisionRuleCondition(x.WidgetQuestionKey!, x.WidgetAnswerKey!)).ToArray()));
        }
        return result;
    }
}
