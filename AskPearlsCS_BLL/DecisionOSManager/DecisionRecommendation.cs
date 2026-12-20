using System.Collections.Generic;
using AskPearlsCS_DAL.app_Repository;
namespace AskPearlsCS_BLL.DecisionOSManager;
public class DecisionRecommendation
{
    public string Key { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? ImageUrl { get; set; }
    public string? Url { get; set; }
    public string? ShortDescription { get; set; }
    public string? Description { get; set; }
    public string? CtaText { get; set; }
    public List<string> Highlights { get; set; } = new();
    public List<DecisionRuleInput> Rules { get; set; } = new();
    public List<DecisionRuleGroup> RuleGroups { get; set; } = new();
}
