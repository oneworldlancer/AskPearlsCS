using AskPearlsCS_DAL.app_Repository;
using AskPearlsCS_DOMAIN.app_ContractsManager;
namespace AskPearlsCS_BLL.app_Service;
public sealed class WidgetDomain_Service(IWidgetDomain_Repository repository) : IWidgetDomain_Service
{
    public Task<bool> IsRuntimeDomainAllowedAsync(string publicKey, string host, CancellationToken ct = default)
        => repository.IsRuntimeDomainAllowedAsync(publicKey, host, ct);
    public Task<bool> IsRuntimeWidgetOwnerAsync(string publicKey, string owner, CancellationToken ct = default)
        => repository.IsRuntimeWidgetOwnerAsync(publicKey, owner, ct);
    public Task<WidgetOperationResult> GetDomainsAsync(string owner, string key) => repository.GetDomainsAsync(owner, key);
    public Task<WidgetOperationResult> AddDomainAsync(string owner, string key, string? domain) => repository.AddDomainAsync(owner, key, domain);
    public Task<WidgetOperationResult> GetRemovalImpactAsync(string owner, string key, string? domain) => repository.GetRemovalImpactAsync(owner, key, domain);
    public Task<WidgetOperationResult> DeleteDomainAsync(string owner, string key, string? domain, string? confirmationToken = null) => repository.DeleteDomainAsync(owner, key, domain, confirmationToken);
    public Task<WidgetOperationResult> BeginVerificationAsync(string owner, string key, string? domain) => repository.BeginVerificationAsync(owner, key, domain);
    public Task<WidgetOperationResult> VerifyDomainAsync(string owner, string key, string? domain) => repository.VerifyDomainAsync(owner, key, domain);
}
