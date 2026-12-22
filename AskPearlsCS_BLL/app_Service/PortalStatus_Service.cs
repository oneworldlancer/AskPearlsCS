using AskPearlsCS_DAL.app_Repository;
using AskPearlsCS_DOMAIN.app_Service;

namespace AskPearlsCS_BLL.app_Service;

public sealed class PortalStatus_Service(IPortalStatus_Repository repository) : IPortalStatus_Service
{
    public async Task<PortalStatus> GetAsync(CancellationToken cancellationToken = default)
    {
        var status = await repository.GetAsync(cancellationToken);
        if (status is null || (!status.IsActive && !status.IsScheduledMaintenance))
            throw new InvalidOperationException("Portal status record is missing or invalid.");

        return status;
    }
}
