using AskPearlsCS_DAL.DBContext;
using AskPearlsCS_DAL.DBModels;

using Microsoft.EntityFrameworkCore;

using System;
using System.Collections.Generic;
using System.Text;

namespace AskPearlsCS_DAL.app_Repository
{

    public sealed class CurrentUser_Repository : ICurrentUser_Repository
    {
        private readonly DBContextModel _db;

        public CurrentUser_Repository(DBContextModel db)
        {
            _db = db;
        }

        private async Task<PortalLoginIdentity?> FindLoginAsync(
            IQueryable<AskpearlsPortalUserLoginList> query, CancellationToken cancellationToken)
        {
            var rows = await query.AsNoTracking().Take(2)
                .Select(x => new { x.OwnerUserTokenId, x.MailId, x.SocialUserId,
                    x.IsActive, x.IsVisible, x.Status, x.LoginType, x.UserLoginId })
                .ToListAsync(cancellationToken);
            if (rows.Count != 1) return null;
            var row = rows[0];
            if (row.IsActive != true || row.IsVisible != true || row.Status != 2 ||
                !string.Equals(row.LoginType, "Google", StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(row.SocialUserId) ||
                string.IsNullOrWhiteSpace(row.OwnerUserTokenId) || row.OwnerUserTokenId.Trim() == "0" ||
                await _db.AskpearlsPortalUserLoginLists.AnyAsync(x =>
                    x.UserLoginId != row.UserLoginId && x.AccountType == "personal" &&
                    x.OwnerUserTokenId == row.OwnerUserTokenId, cancellationToken))
                return null;
            return new PortalLoginIdentity(row.OwnerUserTokenId, row.MailId, row.SocialUserId);
        }

        public Task<PortalLoginIdentity?> GetLoginByGoogleIdAsync(
            string googleId, CancellationToken cancellationToken)
        {
            return FindLoginAsync(_db.AskpearlsPortalUserLoginLists.Where(
                x => x.AccountType == "personal" && x.SocialUserId == googleId), cancellationToken);
        }

        public Task<PortalLoginIdentity?> GetLoginByEmailAsync(
            string email, CancellationToken cancellationToken)
        {
            return FindLoginAsync(_db.AskpearlsPortalUserLoginLists.Where(
                x => x.AccountType == "personal" && x.MailId == email), cancellationToken);
        }

        public Task<AskpearlsPortalUserList?> GetPortalUserByIdAsync(
            long userId, CancellationToken cancellationToken)
        {
            return _db.AskpearlsPortalUserLists.FirstOrDefaultAsync(
                x => x.UserId == userId && x.IsActive != false && x.IsVisible != false,
                cancellationToken);
        }

        public async Task<AskpearlsPortalUserList?>
            GetAccountByOwnerUserTokenIdAsync(
                string ownerUserTokenId,
                CancellationToken cancellationToken)
        {
            var rows = await _db.AskpearlsPortalUserLists.AsNoTracking()
                .Where(x => x.OwnerUserTokenId == ownerUserTokenId)
                .Take(2).ToListAsync(cancellationToken);
            if (rows.Count != 1 || rows[0].IsActive == false || rows[0].IsVisible == false)
                return null;
            return rows[0];
        }

        public Task<AskpearlsPortalUserList?>
            Get_UserByEmailAddressAsync(
                string? email,
                CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(email))
                return Task.FromResult<AskpearlsPortalUserList?>(null);

            return _db.AskpearlsPortalUserLists.FirstOrDefaultAsync(
                x => x.EmailAddress == email && x.IsActive != false && x.IsVisible != false,
                cancellationToken);
           
            
            //return _db.AskpearlsPortalUserAccountLists.FirstOrDefaultAsync(
            //    x => x.OwnerUserTokenId == ownerUserTokenId,
            //    cancellationToken);
        }





    }

}