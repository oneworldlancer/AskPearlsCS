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
            var login = !string.IsNullOrWhiteSpace(googleId)
                ? await _repository.GetLoginByGoogleIdAsync(
                    googleId, cancellationToken)
                : null;

            login ??= !string.IsNullOrWhiteSpace(email)
                ? await _repository.GetLoginByEmailAsync(
                    email, cancellationToken)
                : null;

            if (login is null)
                return null;

            //var portalUser = await _repository.GetPortalUserByIdAsync(
            //    login.UserId, cancellationToken);

            var userModel = await _repository.GetAccountByOwnerUserTokenIdAsync(
                login.UserId.ToString(), cancellationToken);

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