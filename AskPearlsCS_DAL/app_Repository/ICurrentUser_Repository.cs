using AskPearlsCS_DAL.DBModels;

using System;
using System.Collections.Generic;
using System.Text;

namespace AskPearlsCS_DAL.app_Repository
{

    public sealed record PortalLoginIdentity(string? OwnerUserTokenId, string MailId, string? SocialUserId);

    public interface ICurrentUser_Repository
    {
        Task<PortalLoginIdentity?> GetLoginByGoogleIdAsync(
            string googleId, CancellationToken cancellationToken);

        Task<PortalLoginIdentity?> GetLoginByEmailAsync(
            string email, CancellationToken cancellationToken);

        Task<AskpearlsPortalUserList?> GetPortalUserByIdAsync(
            long userId, CancellationToken cancellationToken);

        Task<AskpearlsPortalUserList?> GetAccountByOwnerUserTokenIdAsync(
            string ownerUserTokenId, CancellationToken cancellationToken);
      
        Task<AskpearlsPortalUserList?> Get_UserByEmailAddressAsync(string? email, CancellationToken cancellationToken);
    }
}
