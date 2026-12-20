using System.Collections.Generic;
namespace AskPearlsCS_DAL.app_Repository;
public sealed record DecisionRuleCondition(string QuestionKey, string AnswerKey);
public sealed record DecisionRuleGroup(string RecommendationKey, string Logic, int Priority, string? Reason, IReadOnlyList<DecisionRuleCondition> Conditions);
