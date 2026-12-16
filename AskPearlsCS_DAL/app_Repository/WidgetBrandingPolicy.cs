using AskPearlsCS_DOMAIN.app_ContractsManager;
namespace AskPearlsCS_DAL.app_Repository;

public static class WidgetBrandingPolicy
{
    public const string DefaultFooter = "Powered by AskPearls";
    public const string DefaultHeader = "AskPearls Assistant";
    public static string Optional(string? value) => string.IsNullOrWhiteSpace(value) || value.Trim() == "0" ? "" : value.Trim();
    public static bool HasRestrictedSettings(WidgetDesignDraftRequest v) =>
        Optional(v.BrandName) != "" || Optional(v.LogoUrl) != "" || Optional(v.LogoDataUrl) != "" ||
        (Optional(v.HeaderTitle) is not ("" or DefaultHeader)) ||
        (Optional(v.BrandIcon) is not ("" or "stars")) || v.HideAskPearlsBranding ||
        (Optional(v.Footer) is not ("" or DefaultFooter));
    public static WidgetDesignDraftRequest Effective(WidgetDesignDraftRequest v, bool allowed) => v with
    {
        BrandName = allowed ? Optional(v.BrandName) : "",
        LogoUrl = allowed ? Optional(v.LogoUrl) : "",
        LogoDataUrl = allowed ? Optional(v.LogoDataUrl) : "",
        HeaderTitle = allowed && Optional(v.HeaderTitle) != "" ? Optional(v.HeaderTitle) : DefaultHeader,
        BrandIcon = allowed && Optional(v.BrandIcon) != "" ? Optional(v.BrandIcon) : "stars",
        Footer = allowed ? Optional(v.Footer) : DefaultFooter,
        HideAskPearlsBranding = allowed && v.HideAskPearlsBranding
    };
}
