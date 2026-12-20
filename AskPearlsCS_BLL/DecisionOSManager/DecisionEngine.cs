using System;
using System.Collections.Generic;
using System.Linq;
namespace AskPearlsCS_BLL.DecisionOSManager
{
    public class DecisionEngine : IDecisionEngine
    {
        private const int MaxScorePerQuestion = 50;
        private static readonly StringComparer Comparer = StringComparer.OrdinalIgnoreCase;
        public DecisionResult Evaluate(IEnumerable<DecisionQuestion> questions, IEnumerable<DecisionRecommendation> recommendations, Dictionary<string,string> answers)
        {
            var keys = (questions ?? Enumerable.Empty<DecisionQuestion>()).Select(q => q.Key).Where(k => !string.IsNullOrWhiteSpace(k)).Distinct(Comparer).ToArray();
            var items = (recommendations ?? Enumerable.Empty<DecisionRecommendation>()).Where(r => !string.IsNullOrWhiteSpace(r.Key)).GroupBy(r => r.Key, Comparer).Select(g => g.First()).OrderBy(r => r.Key, Comparer).ToArray();
            var maximum = keys.Length * MaxScorePerQuestion;
            var results = items.Select(r => new RecommendationResult { Key=r.Key, Name=r.Name, ImageUrl=r.ImageUrl, Url=r.Url, ShortDescription=r.ShortDescription, Description=r.Description, CtaText=r.CtaText, Highlights=r.Highlights.ToList(), Score=0, MaximumScore=maximum, Percentage=0, Reasons=new List<string>() }).ToArray();
            if (maximum == 0 || items.Length == 0 || answers == null) return new DecisionResult { Success=false };
            var allRules = items.SelectMany(r => r.Rules).ToArray();
            var persisted = allRules.Any(r => r.UsesPersistedAllocation);
            if (persisted && allRules.Any(r => !r.UsesPersistedAllocation || r.Score < 0 || r.Score > 50)) return new DecisionResult { Success=false };
            foreach (var key in keys)
            {
                var submitted = answers.FirstOrDefault(a => Comparer.Equals(a.Key,key)).Value;
                if (string.IsNullOrWhiteSpace(submitted)) { if (persisted) return new DecisionResult { Success=false }; continue; }
                var matches = items.Select((r,i) => new { Index=i, Rules=r.Rules.Where(rule => rule.Score > 0 && Comparer.Equals(rule.QuestionKey,key) && Comparer.Equals(rule.AnswerValue,submitted)).ToArray() }).Where(m => m.Rules.Length > 0).ToArray();
                if (persisted && (matches.Any(m => m.Rules.Select(r => r.Score).Distinct().Count()!=1) || matches.Sum(m => m.Rules[0].Score)!=MaxScorePerQuestion)) return new DecisionResult { Success=false };
                if (matches.Length == 0) continue;
                var share = MaxScorePerQuestion / matches.Length;
                var remainder = MaxScorePerQuestion % matches.Length;
                for (var i=0;i<matches.Length;i++)
                {
                    var result=results[matches[i].Index];
                    var points=persisted ? matches[i].Rules[0].Score : share+(i<remainder?1:0);
                    result.Score+=points;

                }
            }
            foreach(var result in results) result.Percentage=(int)Math.Round(100.0*result.Score/maximum,MidpointRounding.AwayFromZero);
            var priorities = new Dictionary<string,int>(Comparer);
            for (var i = 0; i < items.Length; i++)
            {
                var result = results[i];
                priorities[result.Key] = int.MaxValue;
                if (result.Score <= 0) continue;
                foreach (var group in items[i].RuleGroups.OrderBy(g => g.Priority))
                {
                    if (group.Conditions.Count == 0) continue;
                    var count = group.Conditions.Count(c => keys.Contains(c.QuestionKey, Comparer) && answers.Any(a => Comparer.Equals(a.Key,c.QuestionKey) && Comparer.Equals(a.Value,c.AnswerKey)));
                    var all = count == group.Conditions.Count;
                    if (!(group.Logic == "all" ? all : group.Logic == "any" && count > 0)) continue;
                    priorities[result.Key] = Math.Min(priorities[result.Key], group.Priority);
                    // A partial ANY match cannot justify arbitrary group-wide prose.
                    var reason = all ? group.Reason?.Trim() : null;
                    if (!string.IsNullOrEmpty(reason) && reason != "0" && !result.Reasons.Contains(reason,Comparer)) result.Reasons.Add(reason);
                }
            }
            var ordered=results.OrderByDescending(r=>r.Score).ThenBy(r=>priorities[r.Key]).ThenBy(r=>r.Key,Comparer).ToList();
            return new DecisionResult { Success=true, MaximumScore=maximum, Recommendations=ordered, BestRecommendation=ordered.FirstOrDefault(r=>r.Score>0) };
        }
    }
}
