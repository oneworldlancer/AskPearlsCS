using System;
using System.Collections.Generic;

namespace AskPearlsCS_DAL.DBModels;

public partial class AskpearlsPortalUserWebsiteWidgetScoringList
{
    public long UwebsiteWidgetScoreId { get; set; }

    public Guid RowViewTokenId { get; set; }

    public string? RowDataTokenId { get; set; }

    public string? DatabaseServerTokenId { get; set; }

    public string? DeviceGlobalId { get; set; }

    public string? PlatformOsid { get; set; }

    public string? AccountType { get; set; }

    public string? OwnerUserTokenId { get; set; }

    public string? OwnerMobileNumberTokenId { get; set; }

    public string? OrganizationTokenId { get; set; }

    public string? CompanyTokenId { get; set; }

    public string? CompanyName { get; set; }

    public string? SessionTokenId { get; set; }

    public string? UserSessionTokenId { get; set; }

    public string? WidgetScoreTokenId { get; set; }

    public string? WidgetSessionTokenId { get; set; }

    public string? WidgetActivityTokenId { get; set; }

    public string? WidgetSessionActivityTokenId { get; set; }

    public string? WidgetSessionStatus { get; set; }

    public string? WebsiteTokenId { get; set; }

    public string? WidgetTokenId { get; set; }

    public string? WidgetPublicKey { get; set; }

    public string? WidgetVersionTokenId { get; set; }

    public string? WidgetQuestionTokenId { get; set; }

    public string? WidgetQuestionKey { get; set; }

    public string? WidgetAnswerTokenId { get; set; }

    public string? WidgetAnswerKey { get; set; }

    public string? RecommendationTokenId { get; set; }

    public string? RecommendationKey { get; set; }

    public int? AllocatedPoints { get; set; }

    public bool? IsActive { get; set; }

    public bool? IsVisible { get; set; }

    public DateTime? CreatedAtUtc { get; set; }

    public DateTime? UpdatedAtUtc { get; set; }

    public int? UploadDay { get; set; }

    public int? UploadMonth { get; set; }

    public int? UploadYear { get; set; }

    public DateTime? UploadDate { get; set; }
}
