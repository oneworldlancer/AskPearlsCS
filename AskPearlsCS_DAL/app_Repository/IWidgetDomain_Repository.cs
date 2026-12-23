using AskPearlsCS_DOMAIN.app_ContractsManager;
namespace AskPearlsCS_DAL.app_Repository;
public interface IWidgetDomain_Repository
{
    Task<bool> IsRuntimeDomainAllowedAsync(string publicKey, string host, CancellationToken ct = default);
    Task<bool> IsRuntimeWidgetOwnerAsync(string publicKey, string owner, CancellationToken ct = default);
    Task<WidgetOperationResult> GetDomainsAsync(string owner, string key);
    Task<WidgetOperationResult> AddDomainAsync(string owner, string key, string? domain);
    Task<WidgetOperationResult> GetRemovalImpactAsync(string owner, string key, string? domain);
    Task<WidgetOperationResult> DeleteDomainAsync(string owner, string key, string? domain, string? confirmationToken = null);
    Task<WidgetOperationResult> BeginVerificationAsync(string owner, string key, string? domain);
    Task<WidgetOperationResult> VerifyDomainAsync(string owner, string key, string? domain);
}
