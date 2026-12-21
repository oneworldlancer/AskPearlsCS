using AskPearls.Domain;
using AskPearlsCS_DAL.app_Repository;
using AskPearlsCS_DOMAIN.app_ContractsManager;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
namespace AskPearlsCS_BLL.app_Service;

public class Widget_Service : IWidget_Service
{
    private readonly IWidget_Repository _widgetRepository;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<Widget_Service> _logger;

    public Widget_Service(IWidget_Repository widgetRepository,
        IServiceScopeFactory scopeFactory, ILogger<Widget_Service> logger)
    {
        _widgetRepository = widgetRepository;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    // The repository has already committed the widget operation. Use a separate
    // notification scope/DbContext, so notification failures cannot contaminate
    // the widget operation or turn a successful save into a failed response.
    private async Task NotifyWidgetAsync(string ownerUserTokenId, string? publicKey,
        string code, string title, string message)
    {
        var key = NotificationWidgetKey.Normalize(publicKey);
        if (key is null)
        {
            _logger.LogWarning("Widget notification {Code} skipped: no valid widget public key.", code);
            return;
        }

        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var notifications = scope.ServiceProvider.GetRequiredService<INotification_Service>();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await notifications.CreateAsync(new NotificationCreateRequest(
                RecipientOwnerUserTokenId: ownerUserTokenId,
                Code: code,
                Type: "widget",
                Title: title,
                Message: message,
                WidgetPublicKey: key), timeout.Token);
        }
        catch (Exception ex)
        {
            // Best-effort in-app delivery: the authoritative widget write is
            // already committed. Do not return a misleading save failure.
            _logger.LogWarning(ex, "Unable to create widget notification {Code}. The widget operation succeeded.", code);
        }
    }

    // The API's own repository returns this canonical location on creation.
    // No client-supplied key is used to identify a newly created widget.
    private static string? CreatedPublicKey(WidgetOperationResult result)
    {
        const string prefix = "/api/widgets/";
        var location = result.Location;
        return location is not null && location.StartsWith(prefix, StringComparison.Ordinal)
            ? NotificationWidgetKey.Normalize(location[prefix.Length..])
            : null;
    }

    public async Task<Widget?> GetPublishedWidgetAsync(string publicKey)
        => string.IsNullOrWhiteSpace(publicKey) ? null : await _widgetRepository.GetPublishedWidgetAsync(publicKey);
    public Task<List<Widget>> GetByCompanyTokenIdAsync(string companyTokenId, CancellationToken cancellationToken = default)
        => _widgetRepository.GetByCompanyTokenIdAsync(companyTokenId, cancellationToken);
    public Task<List<Widget>> GetByOwnerUserTokenIdAsync(string ownerUserTokenId, CancellationToken cancellationToken = default)
        => _widgetRepository.GetByOwnerUserTokenIdAsync(ownerUserTokenId, cancellationToken);
    public Task<WidgetOperationResult> GetMyWidgetsAsync(string ownerUserTokenId)
        => _widgetRepository.GetMyWidgetsAsync(ownerUserTokenId);
    public Task<WidgetOperationResult> GetMyWebsitesAsync(string ownerUserTokenId)
        => _widgetRepository.GetMyWebsitesAsync(ownerUserTokenId);
    public async Task<WidgetOperationResult> CreateWidgetAsync(string ownerUserTokenId, CreateWidgetRequest? request)
    {
        var result = await _widgetRepository.CreateWidgetAsync(ownerUserTokenId, request);
        if (result.Outcome == WidgetOperationOutcome.Created)
            await NotifyWidgetAsync(ownerUserTokenId, CreatedPublicKey(result), "WIDGET_CREATED",
                "New Widget Created", "Your new AskPearls widget was created successfully.");
        return result;
    }
    // Widget Builder saves basics, then configuration. Notify only from the
    // configuration endpoint; notifying here would create two rows per save.
    public Task<WidgetOperationResult> UpdateWidgetBasicsAsync(string ownerUserTokenId, string publicKey, UpdateWidgetBasicsRequest? request)
        => _widgetRepository.UpdateWidgetBasicsAsync(ownerUserTokenId, publicKey, request);
    public async Task<WidgetOperationResult> SaveDesignDraftAsync(string ownerUserTokenId, string publicKey, WidgetDesignDraftRequest? request)
    {
        var result = await _widgetRepository.SaveDesignDraftAsync(ownerUserTokenId, publicKey, request);
        // Even an unchanged configuration can follow a successful basics-only
        // edit. Confirm the successful save action, not a version increment.
        if (result.Outcome == WidgetOperationOutcome.Ok)
            await NotifyWidgetAsync(ownerUserTokenId, publicKey, "WIDGET_DRAFT_SAVED",
                "Widget Draft Saved", "Your latest widget draft was saved successfully.");
        return result;
    }
    public async Task<WidgetOperationResult> PublishDesignDraftAsync(string ownerUserTokenId, string publicKey)
    {
        var result = await _widgetRepository.PublishDesignDraftAsync(ownerUserTokenId, publicKey);
        if (result.Outcome == WidgetOperationOutcome.Ok)
            await NotifyWidgetAsync(ownerUserTokenId, publicKey, "WIDGET_PUBLISHED",
                "Widget Published Successfully", "Your AskPearls widget has been published successfully and is ready to receive visitor interactions.");
        return result;
    }
    public Task<WidgetOperationResult> GetBrandingPermissionsAsync(string ownerUserTokenId) => _widgetRepository.GetBrandingPermissionsAsync(ownerUserTokenId);
    public Task<WidgetOperationResult> GetEffectivePublishedDesignAsync(string publicKey) => _widgetRepository.GetEffectivePublishedDesignAsync(publicKey);

    public Task<WidgetOperationResult> GetPublishingReadinessAsync(string ownerUserTokenId, string publicKey)
        => _widgetRepository.GetPublishingReadinessAsync(ownerUserTokenId, publicKey);
    public Task<WidgetOperationResult> GetDesignDraftAsync(string ownerUserTokenId, string publicKey)
        => _widgetRepository.GetDesignDraftAsync(ownerUserTokenId, publicKey);
    public Task<WidgetOperationResult> GetQuestionDraftAsync(string ownerUserTokenId, string publicKey, IReadOnlyList<Question> publishedQuestions)
        => _widgetRepository.GetQuestionDraftAsync(ownerUserTokenId, publicKey, publishedQuestions);
    public async Task<WidgetOperationResult> SaveQuestionDraftAsync(string ownerUserTokenId, string publicKey, WidgetQuestionsDraftRequest? request)
    {
        var result = await _widgetRepository.SaveQuestionDraftAsync(ownerUserTokenId, publicKey, request);
        if (result.Outcome == WidgetOperationOutcome.Ok)
            await NotifyWidgetAsync(ownerUserTokenId, publicKey, "WIDGET_QUESTIONS_UPDATED",
                "Questions & Answers Updated", "Your widget questions and answers were saved successfully.");
        return result;
    }
    public Task<WidgetOperationResult> GetRecommendationDraftAsync(string ownerUserTokenId, string publicKey)
        => _widgetRepository.GetRecommendationDraftAsync(ownerUserTokenId, publicKey);
    public async Task<WidgetOperationResult> SaveRecommendationDraftAsync(string ownerUserTokenId, string publicKey, RecommendationDraftRequest? request)
    {
        var result = await _widgetRepository.SaveRecommendationDraftAsync(ownerUserTokenId, publicKey, request);
        if (result.Outcome == WidgetOperationOutcome.Ok)
            await NotifyWidgetAsync(ownerUserTokenId, publicKey, "WIDGET_RECOMMENDATIONS_UPDATED",
                "Recommendation Items Updated", "Your widget recommendation items were saved successfully.");
        return result;
    }
    public Task<WidgetOperationResult> GetDecisionRuleDraftAsync(string ownerUserTokenId, string publicKey)
        => _widgetRepository.GetDecisionRuleDraftAsync(ownerUserTokenId, publicKey);
    public async Task<WidgetOperationResult> SaveDecisionRuleDraftAsync(string ownerUserTokenId, string publicKey, DecisionRulesDraftRequest? request)
    {
        var result = await _widgetRepository.SaveDecisionRuleDraftAsync(ownerUserTokenId, publicKey, request);
        if (result.Outcome == WidgetOperationOutcome.Ok)
            await NotifyWidgetAsync(ownerUserTokenId, publicKey, "WIDGET_RULES_UPDATED",
                "Decision Rules Updated", "Your widget decision rules were saved successfully.");
        return result;
    }
}

