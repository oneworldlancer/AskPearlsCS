// Static regression checks only. Run from project root; no database connection.
const fs = require('node:fs');
const path = require('node:path');
const assert = require('node:assert/strict');
const root = path.resolve(__dirname, '..');
const read = file => fs.readFileSync(path.join(root, file), 'utf8');
const repo = read('AskPearlsCS_DAL/app_Repository/GoogleAuth_Repository.cs');
const current = read('AskPearlsCS_DAL/app_Repository/CurrentUser_Repository.cs');
const service = read('AskPearlsCS_BLL/app_Service/AccountProvisioning_Service.cs');
const currentService = read('AskPearlsCS_BLL/app_Service/CurrentUser_Service.cs');
const api = read('AskPearlsCS_API/Program.cs');
const migration = read('QA/Migrate-PortalUserLogin.sql');
const tests = {
  'New login DbSet used by both repositories': () => [repo, current].forEach(s => assert.match(s, /\.AskpearlsPortalUserLoginLists/)),
  'Old login DbSet not used by replaced auth paths': () => [repo, current, api].forEach(s => assert.doesNotMatch(s, /\.UserLogins\b|new UserLogin\b/)),
  'New login uses owner token, not numeric login ID': () => {
    assert.match(repo, /OwnerUserTokenId = portalUser\.OwnerUserTokenId/);
    assert.match(repo, /return \(portalUser\.UserId,/);
    assert.match(repo, /return \(user\.UserId,/);
    assert.match(service, /GoogleAuthResult\(account\.UserId,/);
    assert.doesNotMatch(service, /account\.Login/);
  },
  'Google provisioning remains transactional and invokes existing avatar flow': () => {
    assert.match(repo, /IsolationLevel\.Serializable/);
    assert.match(repo, /InitializeAsync\(user, false, googleAvatarImageUrl/);
    assert.match(repo, /InitializeAsync\(portalUser, true, googleAvatarImageUrl/);
  },
  'Subject and email must both match': () => {
    assert.match(repo, /login\.SocialUserId, googleId, StringComparison\.Ordinal/);
    assert.match(currentService, /login\.SocialUserId, googleId, StringComparison\.Ordinal/);
    assert.match(currentService, /login\.MailId\.Trim\(\), email\.Trim\(\), StringComparison\.OrdinalIgnoreCase/);
    assert.match(currentService, /GetAccountByOwnerUserTokenIdAsync\(/);
  },
  'Migration preview is default and conflicts block apply': () => {
    assert.match(migration, /DECLARE @Apply bit = 0/);
    assert.match(migration, /IF @Apply = 0[\s\S]*?ROLLBACK TRANSACTION;[\s\S]*?RETURN;/);
    assert.match(migration, /WHERE Decision LIKE N'BLOCK:%'\)[\s\S]*?THROW/);
    assert.doesNotMatch(migration, /(?:DELETE FROM|DROP TABLE)\s+dbo\./i);
    assert.match(migration, /FROM #LoginCandidates WHERE Decision = N'INSERT'/);
  },
  'Legacy Google API write endpoints are retired': () => {
    assert.match(api, /\/api\/auth\/google\/start"[\s\S]*?410/);
    assert.match(api, /\/api\/auth\/google\/complete"[\s\S]*?410/);
  }
};
for (const [name, test] of Object.entries(tests)) { test(); console.log('PASS: ' + name); }
console.log('All static Portal login source checks passed. Run SQL and browser QA separately.');
