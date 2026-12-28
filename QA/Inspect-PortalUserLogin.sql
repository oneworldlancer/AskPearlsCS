-- Read-only post-migration / post-login checks. Select ASKPEARLSDB in SSMS.
SET NOCOUNT ON;
IF DB_NAME() <> N'ASKPEARLSDB'
    THROW 51000, 'Select ASKPEARLSDB first.', 1;

SELECT COUNT_BIG(*) AS LegacyRows FROM dbo.UserLogin;
SELECT COUNT_BIG(*) AS NewLoginRows FROM dbo.ASKPEARLS_PORTAL_USER_LOGIN_LIST;

-- UserLoginID is independent of UserID. Never join those numeric IDs.
SELECT l.UserLoginID, u.UserID, l.AccountType, l.loginType, l.status,
       l.IsActive, l.IsVisible,
       CONVERT(bit, CASE WHEN NULLIF(TRIM(l.socialUSerID), '') IS NULL
                         THEN 0 ELSE 1 END) AS HasGoogleSubject,
       CONVERT(bit, CASE WHEN u.UserID IS NOT NULL
                         AND LOWER(TRIM(u.EmailAddress)) = LOWER(TRIM(l.mailId))
                         THEN 1 ELSE 0 END) AS EmailMatches,
       l.RegistrationDate
FROM dbo.ASKPEARLS_PORTAL_USER_LOGIN_LIST l
LEFT JOIN dbo.ASKPEARLS_PORTAL_USER_LIST u ON u.OwnerUserTokenID = l.OwnerUserTokenID
WHERE l.AccountType = N'personal' AND LOWER(TRIM(l.loginType)) = 'google'
ORDER BY l.UserLoginID;

-- Expect zero rows in each duplicate result.
SELECT MIN(UserLoginID) AS FirstConflictingLoginID, COUNT_BIG(*) AS DuplicateOwnerCount
FROM dbo.ASKPEARLS_PORTAL_USER_LOGIN_LIST
WHERE AccountType = N'personal'
GROUP BY OwnerUserTokenID HAVING COUNT_BIG(*) > 1;
SELECT MIN(UserLoginID) AS FirstConflictingLoginID, COUNT_BIG(*) AS DuplicateEmailCount
FROM dbo.ASKPEARLS_PORTAL_USER_LOGIN_LIST
WHERE AccountType = N'personal'
GROUP BY LOWER(TRIM(mailId)) HAVING COUNT_BIG(*) > 1;
SELECT MIN(UserLoginID) AS FirstConflictingLoginID, COUNT_BIG(*) AS DuplicateSubjectCount
FROM dbo.ASKPEARLS_PORTAL_USER_LOGIN_LIST
WHERE AccountType = N'personal' AND NULLIF(TRIM(socialUSerID), '') IS NOT NULL
GROUP BY socialUSerID HAVING COUNT_BIG(*) > 1;

-- Expect zero unmatched source Google rows following migration.
SELECT l.userID AS UnmatchedLegacyUserID
FROM dbo.UserLogin l
LEFT JOIN dbo.ASKPEARLS_PORTAL_USER_LIST u ON u.UserID = l.userID
WHERE LOWER(TRIM(l.loginType)) = 'google'
  AND NOT EXISTS (SELECT 1 FROM dbo.ASKPEARLS_PORTAL_USER_LOGIN_LIST n
    WHERE n.AccountType = N'personal' AND LOWER(TRIM(n.loginType)) = 'google'
      AND n.OwnerUserTokenID = u.OwnerUserTokenID
      AND LOWER(TRIM(n.mailId)) = LOWER(TRIM(l.mailId))
      AND n.socialUSerID COLLATE Latin1_General_100_BIN2 =
          l.socialUSerID COLLATE Latin1_General_100_BIN2);
