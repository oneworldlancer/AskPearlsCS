using AskPearlsCS_DAL.DBModels;

namespace AskPearlsCS_DAL.app_Repository;

public interface IAccountProvisioning_Repository
{
    // Called only inside the serializable Google registration transaction.
    Task InitializeAsync(AskpearlsPortalUserList user, bool isNewUser, string? googleAvatarImageUrl, CancellationToken ct);
}
