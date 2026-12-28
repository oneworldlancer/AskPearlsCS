using AskPearlsCS_DAL.app_Repository;

using System;
using System.Collections.Generic;
using System.Text;

namespace AskPearlsCS_BLL.app_Service
{

    public sealed class CurrentUser_Service : ICurrentUser_Service
    {
        private readonly ICurrentUser_Repository _repository;

        public CurrentUser_Service(ICurrentUser_Repository repository)
        {
            _repository = repository;
        }

        public async Task<CurrentUserDto?> GetCurrentUserAsync(
            string? googleId,
            string? email,
            CancellationToken cancellationToken)
        {
            // This endpoint uses authenticated Google claims. Never fall back
            // from a mismatched subject to an email-only login.
            if (string.IsNullOrWhiteSpace(googleId) || string.IsNullOrWhiteSpace(email))
                return null;
            var login = await _repository.GetLoginByGoogleIdAsync(googleId, cancellationToken);
            if (login is null || !string.Equals(login.SocialUserId, googleId, StringComparison.Ordinal) ||
                !string.Equals(login.MailId.Trim(), email.Trim(), StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(login.OwnerUserTokenId))
                return null;

            var userModel = await _repository.GetAccountByOwnerUserTokenIdAsync(
                login.OwnerUserTokenId, cancellationToken);

            var ownerUserTokenId = userModel?.OwnerUserTokenId;
            var emailAddress = userModel?.EmailAddress;
            if (userModel is null || string.IsNullOrWhiteSpace(ownerUserTokenId) ||
                ownerUserTokenId.Trim() == "0" || string.IsNullOrWhiteSpace(emailAddress) ||
                !string.Equals(emailAddress.Trim(), email.Trim(), StringComparison.OrdinalIgnoreCase))
                return null;

            return new CurrentUserDto(
                ownerUserTokenId,
                userModel.FirstName,
                userModel.LastName,
                emailAddress);
            
            //,
            //    userModel?.UserId,
            //    userModel?.AccountType
        }
  
    
    

public async Task<CurrentUserDto?> Get_UserByEmailAddressAsync(
          string? email,
            CancellationToken cancellationToken)
        {
           
            var userModel = await _repository.Get_UserByEmailAddressAsync(
                email, cancellationToken);

            var ownerUserTokenId = userModel?.OwnerUserTokenId;
            var emailAddress = userModel?.EmailAddress;
            if (userModel is null || string.IsNullOrWhiteSpace(ownerUserTokenId) ||
                ownerUserTokenId.Trim() == "0" || string.IsNullOrWhiteSpace(emailAddress))
                return null;

            return new CurrentUserDto(
                ownerUserTokenId,
                userModel.FirstName,
                userModel.LastName,
                emailAddress);
            
            //,
            //    userModel?.UserId,
            //    userModel?.AccountType
        }
    }

}