-- READ ONLY. Run in the LOCAL ASKPEARLSDB after signing into Google again.
-- Change only the email. Never execute a database migration for this feature.
SET NOCOUNT ON;
DECLARE @Email nvarchar(256) = N'your-test-email@gmail.com';

SELECT u.UserID, u.EmailAddress,
       a.UAvatarImageID, a.ImageCode, a.ImageType, a.ImageURL,
       a.IsProfile, a.IsAvatar, a.IsPersonalAvatar, a.IsPersonal,
       a.IsActive, a.IsVisible, a.IsUpload, a.IsTemp, a.UploadDate
FROM dbo.ASKPEARLS_PORTAL_USER_LIST u
LEFT JOIN dbo.ASKPEARLS_PORTAL_USER_AVATAR_IMAGE_LIST a
    ON a.OwnerUserTokenID = u.OwnerUserTokenID
   AND a.AccountType = N'personal'
   AND a.ImageCode = N'askpearls.google.avatar'
   AND a.ImageType = N'google'
WHERE u.EmailAddress = @Email
ORDER BY a.UAvatarImageID DESC;

SELECT u.UserID, COUNT(a.UAvatarImageID) AS GoogleAvatarRecords
FROM dbo.ASKPEARLS_PORTAL_USER_LIST u
LEFT JOIN dbo.ASKPEARLS_PORTAL_USER_AVATAR_IMAGE_LIST a
    ON a.OwnerUserTokenID = u.OwnerUserTokenID
   AND a.AccountType = N'personal'
   AND a.ImageCode = N'askpearls.google.avatar'
   AND a.ImageType = N'google'
WHERE u.EmailAddress = @Email
GROUP BY u.UserID;
-- Expected: one managed record with HTTPS ImageURL and active/visible flags.
