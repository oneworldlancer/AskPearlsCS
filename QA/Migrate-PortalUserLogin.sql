-- LOCAL / STAGING FIRST. Select ASKPEARLSDB in SSMS.
-- Stop API/Portal and back up the database before applying.
-- Preview is the default: no application rows are changed.
-- Google identities only; other legacy login types remain archived.
SET NOCOUNT ON;
SET XACT_ABORT ON;
DECLARE @Apply bit = 0; -- Change to 1 only after reviewing the preview.
IF DB_NAME() <> N'ASKPEARLSDB'
    THROW 51000, 'Select ASKPEARLSDB first.', 1;
IF @@TRANCOUNT <> 0
    THROW 51001, 'Run from a new SSMS session without an open transaction.', 1;
IF OBJECT_ID(N'dbo.UserLogin', N'U') IS NULL
    OR OBJECT_ID(N'dbo.ASKPEARLS_PORTAL_USER_LOGIN_LIST', N'U') IS NULL
    OR OBJECT_ID(N'dbo.ASKPEARLS_PORTAL_USER_LIST', N'U') IS NULL
    THROW 51002, 'Required source, target or user table is missing.', 1;
DROP TABLE IF EXISTS #LoginCandidates;
BEGIN TRY
    SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
    BEGIN TRANSACTION;

    SELECT COUNT_BIG(*) AS LegacyRows,
           COUNT_BIG(CASE WHEN LOWER(TRIM(loginType)) = 'google' THEN 1 END) AS LegacyGoogleRows,
           COUNT_BIG(CASE WHEN LOWER(TRIM(loginType)) <> 'google' OR loginType IS NULL THEN 1 END) AS NonGoogleRowsNotMigrated
    FROM dbo.UserLogin;
    SELECT COUNT_BIG(*) AS TargetRowsBefore
    FROM dbo.ASKPEARLS_PORTAL_USER_LOGIN_LIST;

    SELECT l.userID AS LegacyUserID, LOWER(TRIM(l.mailId)) AS MailId,
           l.socialUSerID AS SocialUserID, l.socialUSerName AS SocialUserName,
           l.firstName AS FirstName, l.RegistrationDate, l.RegistrationTime,
           l.status AS LoginStatus, u.OwnerUserTokenID,
           CONVERT(bit, CASE WHEN l.status = 2 AND u.UserID IS NOT NULL
                                AND ISNULL(u.IsActive, 1) = 1 AND ISNULL(u.IsVisible, 1) = 1
                               THEN 1 ELSE 0 END) AS IsActive,
           CONVERT(bit, ISNULL(u.IsVisible, 1)) AS IsVisible,
           CONVERT(nvarchar(200), CASE
             WHEN u.UserID IS NULL THEN N'BLOCK: no corresponding portal user'
             WHEN NULLIF(TRIM(u.OwnerUserTokenID), N'') IS NULL OR TRIM(u.OwnerUserTokenID) = N'0'
                THEN N'BLOCK: missing owner token'
             WHEN NULLIF(TRIM(l.mailId), '') IS NULL OR NULLIF(TRIM(u.EmailAddress), N'') IS NULL
                OR LOWER(TRIM(l.mailId)) <> LOWER(TRIM(u.EmailAddress))
                THEN N'BLOCK: email missing or inconsistent'
             WHEN NULLIF(TRIM(l.socialUSerID), '') IS NULL
                OR DATALENGTH(l.socialUSerID) <> DATALENGTH(TRIM(l.socialUSerID))
                THEN N'BLOCK: missing or malformed Google subject'
             WHEN l.RegistrationDate IS NULL OR l.RegistrationTime IS NULL OR l.status IS NULL
                THEN N'BLOCK: missing required registration fields'
             ELSE N'INSERT' END) AS Decision
    INTO #LoginCandidates
    FROM dbo.UserLogin l
    LEFT JOIN dbo.ASKPEARLS_PORTAL_USER_LIST u ON u.UserID = l.userID
    WHERE LOWER(TRIM(l.loginType)) = 'google';

    -- Detect duplicate identities across ALL legacy login types.
    UPDATE c SET Decision = N'BLOCK: ambiguous legacy identity'
    FROM #LoginCandidates c
    WHERE c.Decision = N'INSERT' AND
       (SELECT COUNT_BIG(*) FROM dbo.UserLogin l
        WHERE l.userID = c.LegacyUserID OR LOWER(TRIM(l.mailId)) = c.MailId
          OR l.socialUSerID = c.SocialUserID) <> 1;

    UPDATE c SET Decision = N'BLOCK: ambiguous portal owner or email'
    FROM #LoginCandidates c
    WHERE c.Decision = N'INSERT' AND
       (SELECT COUNT_BIG(*) FROM dbo.ASKPEARLS_PORTAL_USER_LIST u
        WHERE u.OwnerUserTokenID = c.OwnerUserTokenID
           OR LOWER(TRIM(u.EmailAddress)) = c.MailId
           OR LOWER(TRIM(u.Email)) = c.MailId) <> 1;

    -- Detect both exact existing matches and conflicting target rows.
    UPDATE c SET Decision = CASE
      WHEN t.MatchCount = 1 AND t.ExactCount = 1 THEN N'ALREADY_MIGRATED'
      ELSE N'BLOCK: conflicting or duplicate target identity' END
    FROM #LoginCandidates c
    CROSS APPLY (
      SELECT COUNT_BIG(*) AS MatchCount,
             COUNT_BIG(CASE WHEN t.OwnerUserTokenID = c.OwnerUserTokenID
                AND LOWER(TRIM(t.mailId)) = c.MailId
                AND t.socialUSerID COLLATE Latin1_General_100_BIN2 =
                    c.SocialUserID COLLATE Latin1_General_100_BIN2
                AND LOWER(TRIM(t.loginType)) = 'google' AND t.AccountType = N'personal'
                AND t.status = c.LoginStatus AND t.IsActive = c.IsActive AND t.IsVisible = c.IsVisible
                THEN 1 END) AS ExactCount
      FROM dbo.ASKPEARLS_PORTAL_USER_LOGIN_LIST t
      WHERE t.AccountType = N'personal' AND
            (t.OwnerUserTokenID = c.OwnerUserTokenID OR LOWER(TRIM(t.mailId)) = c.MailId
                OR t.socialUSerID = c.SocialUserID)
    ) t
    WHERE c.Decision = N'INSERT' AND t.MatchCount > 0;

    SELECT LegacyUserID, LoginStatus, IsActive, IsVisible, Decision
    FROM #LoginCandidates ORDER BY LegacyUserID;
    SELECT Decision, COUNT_BIG(*) AS RowCount
    FROM #LoginCandidates GROUP BY Decision ORDER BY Decision;

    IF @Apply = 0
    BEGIN
        ROLLBACK TRANSACTION;
        SET TRANSACTION ISOLATION LEVEL READ COMMITTED;
        PRINT 'PREVIEW ONLY: no application data changed.';
        RETURN;
    END;

    IF EXISTS (SELECT 1 FROM #LoginCandidates WHERE Decision LIKE N'BLOCK:%')
        THROW 51003, 'Migration blocked. Resolve every reported conflict before applying.', 1;

    DECLARE @Now datetime2(0) = SYSUTCDATETIME();
    INSERT dbo.ASKPEARLS_PORTAL_USER_LOGIN_LIST
        (RowViewTokenID, RowDataTokenID, AccountType, OwnerUserTokenID,
         firstName, mailId, RegistrationDate, RegistrationTime, status, loginType,
         socialUSerName, socialUSerID, IsActive, IsVisible, IsDeviceOnRegister,
         UploadDate, UploadDay, UploadMonth, UploadYear)
    SELECT NEWID(), REPLACE(CONVERT(nvarchar(36), NEWID()), N'-', N''), N'personal',
           OwnerUserTokenID, FirstName, MailId, RegistrationDate, RegistrationTime,
           LoginStatus, 'Google', SocialUserName, SocialUserID, IsActive, IsVisible, 0,
           @Now, DAY(@Now), MONTH(@Now), YEAR(@Now)
    FROM #LoginCandidates WHERE Decision = N'INSERT';
    DECLARE @Inserted int = @@ROWCOUNT;
    COMMIT TRANSACTION;
    SET TRANSACTION ISOLATION LEVEL READ COMMITTED;
    SELECT @Inserted AS InsertedRows;
    PRINT 'Migration completed; legacy rows retained.';
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    SET TRANSACTION ISOLATION LEVEL READ COMMITTED;
    THROW;
END CATCH;
