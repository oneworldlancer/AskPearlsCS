using AskPearlsCS_BLL.app_Service;
using AskPearlsCS_BLL.DecisionOSManager;
using AskPearlsCS_BLL.DTOs;
using AskPearlsCS_DAL.app_Repository;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AskPearlsCS_BLL.WidgetDecision
{
    public class WidgetDecisionService : IWidgetDecisionService
    {
        private readonly IWidgetVersion_Service _widgetVersionService;
        private readonly IQuestion_Service _questionService;
        private readonly IAnswer_Service _answerService;
        private readonly IRecommendationItem_Service _recommendationService;
        private readonly IDecisionRule_Service _decisionRuleService;
        private readonly IDecisionEngine _decisionEngine;
        private readonly IWidgetScoring_Repository _scoring;
        private readonly IDecisionRule_Repository _ruleRepository;
        public WidgetDecisionService(IWidgetVersion_Service widgetVersionService, IQuestion_Service questionService, IAnswer_Service answerService, IRecommendationItem_Service recommendationService, IDecisionRule_Service decisionRuleService, IDecisionEngine decisionEngine, IWidgetScoring_Repository scoring, IDecisionRule_Repository ruleRepository)
        {
            _widgetVersionService=widgetVersionService;
            _questionService=questionService;
            _answerService=answerService;
            _recommendationService=recommendationService;
            _decisionRuleService=decisionRuleService;
            _decisionEngine=decisionEngine;
            _scoring=scoring;
            _ruleRepository=ruleRepository;
        }
        public async Task<DecisionResult> EvaluateAsync(DecisionEvaluationRequest request)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.WidgetKey) || request.Answers == null || request.Answers.Count == 0) return Failure();
            var version=await _widgetVersionService.GetPublishedVersionAsync(request.WidgetKey);
            if (version == null || string.IsNullOrWhiteSpace(version.VersionTokenId)) return Failure();
            var questions=await _questionService.GetPublishedQuestionsAsync(request.WidgetKey);
            if (questions == null || questions.Count == 0) return Failure();
            var questionKeys=questions.Select(q=>q.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (request.Answers.Keys.Any(key=>!questionKeys.Contains(key))) return Failure();
            var validatedAnswers=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            foreach(var question in questions)
            {
                if (!request.Answers.TryGetValue(question.Key,out var submittedAnswer) || string.IsNullOrWhiteSpace(submittedAnswer)) return Failure();
                var activeAnswers=await _answerService.GetActiveByQuestionAsync(request.WidgetKey,question.QuestionTokenId,version.VersionTokenId);
                var matchedAnswer=activeAnswers.FirstOrDefault(answer=>string.Equals(answer.Key,submittedAnswer,StringComparison.OrdinalIgnoreCase));
                if(matchedAnswer==null) return Failure();
                validatedAnswers[question.Key]=matchedAnswer.Key;
            }
            var widgetTokenId=questions.Select(q=>q.WidgetTokenId).FirstOrDefault(token=>!string.IsNullOrWhiteSpace(token));
            if(string.IsNullOrWhiteSpace(widgetTokenId)) return Failure();
            var recommendationItems=await _recommendationService.GetActiveByWidgetVersionAsync(request.WidgetKey,widgetTokenId,version.VersionTokenId);
            var decisionRules=await _decisionRuleService.GetActiveByWidgetVersionAsync(request.WidgetKey,widgetTokenId,version.VersionTokenId);
            if(recommendationItems.Count==0 || decisionRules.Count==0) return Failure();
            IReadOnlyList<ScoringAllocation>? allocations;
            try { allocations=await _scoring.GetPublishedAllocationsAsync(request.WidgetKey,widgetTokenId,version.VersionTokenId); }
            catch(InvalidOperationException) { return Failure(); }
            var groups=await _ruleRepository.GetActiveGroupsAsync(request.WidgetKey,widgetTokenId,version.VersionTokenId);
            var decisionQuestions=questions.Select(question=>new DecisionQuestion { Key=question.Key }).ToList();
            var decisionRecommendations=recommendationItems.Select(recommendation=>
            {
                var rules=decisionRules.Where(rule=>string.Equals(rule.RecommendationKey,recommendation.Key,StringComparison.OrdinalIgnoreCase)).Select(rule=>new DecisionRuleInput { QuestionKey=rule.WidgetQuestionKey, AnswerValue=rule.WidgetAnswerKey, Score=rule.Score, Reason=rule.Reason }).Where(rule=>!string.IsNullOrWhiteSpace(rule.QuestionKey)&&!string.IsNullOrWhiteSpace(rule.AnswerValue)).ToList();
                if(allocations!=null)
                {
                    var configured=new List<DecisionRuleInput>();
                    foreach(var a in allocations.Where(a=>string.Equals(a.RecommendationKey,recommendation.Key,StringComparison.OrdinalIgnoreCase)))
                    {
                        var reasons=rules.Where(r=>string.Equals(r.QuestionKey,a.QuestionKey,StringComparison.OrdinalIgnoreCase)&&string.Equals(r.AnswerValue,a.AnswerKey,StringComparison.OrdinalIgnoreCase)).Select(r=>r.Reason).DefaultIfEmpty(null);
                        foreach(var reason in reasons) configured.Add(new DecisionRuleInput { QuestionKey=a.QuestionKey, AnswerValue=a.AnswerKey, Score=a.Points, Reason=reason, UsesPersistedAllocation=true });
                    }
                    rules=configured;
                }
                return new DecisionRecommendation { Key=recommendation.Key, Name=recommendation.Name, ImageUrl=recommendation.ImageUrl, Url=recommendation.Url, ShortDescription=recommendation.ShortDescription, Description=recommendation.Description, CtaText=recommendation.CtaText, Highlights=recommendation.Highlights??new List<string>(), Rules=rules, RuleGroups=groups.Where(g=>string.Equals(g.RecommendationKey,recommendation.Key,StringComparison.OrdinalIgnoreCase)).ToList() };
            }).ToList();
            if(allocations==null && decisionRecommendations.Any(r=>r.Rules.Count==0)) return Failure();
            if(allocations!=null && !decisionRecommendations.SelectMany(r=>r.Rules).Any(r=>r.UsesPersistedAllocation)) return Failure();
            // Reject a publication change during the multi-query read.
            var current=await _widgetVersionService.GetPublishedVersionAsync(request.WidgetKey);
            if(current==null || current.VersionTokenId!=version.VersionTokenId) return Failure();
            return _decisionEngine.Evaluate(decisionQuestions,decisionRecommendations,validatedAnswers);
        }
        private static DecisionResult Failure()=>new DecisionResult { Success=false, MaximumScore=0, Recommendations=new(), BestRecommendation=null };
    }
}
