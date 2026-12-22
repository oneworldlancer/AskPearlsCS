using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using AskPearlsCS_DOMAIN.app_Service;
using Microsoft.Data.SqlClient;

namespace AskPearlsCS_DAL.app_Repository;

public sealed class WebmasterOperations_Repository(string connectionString) : IWebmasterOperations
{
    private const string Columns = "PortalStatusCode, MaintenanceTitle, MaintenanceMessage, MaintenanceStartAtUtc, MaintenanceEndAtUtc, UpdatedAtUtc";
    private const string Table = "dbo.ASKPEARLS_PORTAL_APPLICATION_STATUS_LIST";
    private const string Audit = "dbo.ASKPEARLS_PORTAL_WEBMASTER_STATUS_AUDIT_LIST";
    public static string Version(WebmasterStatus value) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));

    private static async Task<WebmasterStatus> ReadStatus(SqlConnection cn, SqlTransaction? tx, CancellationToken ct)
    {
        using var cmd = new SqlCommand($"SELECT {Columns} FROM {Table} {(tx is null ? "" : "WITH (UPDLOCK,HOLDLOCK)")} WHERE PortalStatusID=1", cn, tx);
        using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) throw new InvalidOperationException("Portal status row is missing.");
        return new(r.GetString(0), r.IsDBNull(1)?null:r.GetString(1), r.IsDBNull(2)?null:r.GetString(2),
            r.IsDBNull(3)?null:r.GetDateTime(3), r.IsDBNull(4)?null:r.GetDateTime(4), r.GetDateTime(5));
    }
    public async Task<WebmasterStatus> GetStatusAsync(CancellationToken ct)
    {
        await using var cn = new SqlConnection(connectionString);
        await cn.OpenAsync(ct);
        return await ReadStatus(cn,null,ct);
    }
    public async Task<bool> ChangeStatusAsync(WebmasterChange change, string actor, CancellationToken ct)
    {
        if (change.Code is not ("active" or "maintenance") || string.IsNullOrWhiteSpace(actor) ||
            actor.Length > 200 || change.Title?.Length > 200 || change.Message?.Length > 4000)
            throw new ArgumentException("Invalid status change.");
        await using var cn = new SqlConnection(connectionString);
        await cn.OpenAsync(ct);
        await using var tx = (SqlTransaction) await cn.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        var old = await ReadStatus(cn,tx,ct);
        if (Version(old) != change.Version) { await tx.RollbackAsync(ct); return false; }
        using var cmd = new SqlCommand($"""
            UPDATE {Table}
            SET PortalStatusCode=@code,
                MaintenanceTitle=CASE WHEN @code=N'maintenance' THEN @title ELSE NULL END,
                MaintenanceMessage=CASE WHEN @code=N'maintenance' THEN @message ELSE NULL END,
                MaintenanceStartAtUtc=CASE WHEN @code=N'active' THEN NULL WHEN PortalStatusCode=N'maintenance' THEN COALESCE(MaintenanceStartAtUtc,SYSUTCDATETIME()) ELSE SYSUTCDATETIME() END,
                MaintenanceEndAtUtc=CASE WHEN @code=N'maintenance' THEN @end ELSE NULL END,
                UpdatedAtUtc=SYSUTCDATETIME()
            WHERE PortalStatusID=1;
            """,cn,tx);
        cmd.Parameters.Add("@code",SqlDbType.NVarChar,30).Value=change.Code;
        cmd.Parameters.Add("@title",SqlDbType.NVarChar,200).Value=(object?)change.Title??DBNull.Value;
        cmd.Parameters.Add("@message",SqlDbType.NVarChar,-1).Value=(object?)change.Message??DBNull.Value;
        cmd.Parameters.Add("@end",SqlDbType.DateTime2).Value=(object?)change.EndUtc??DBNull.Value;
        if(await cmd.ExecuteNonQueryAsync(ct)!=1) throw new InvalidOperationException("Status row update failed.");
        var next=await ReadStatus(cn,tx,ct);
        using var log=new SqlCommand($"INSERT INTO {Audit}(ActorSubject,PreviousCode,NewCode,PreviousSnapshot,NewSnapshot) VALUES(@actor,@old,@new,@before,@after)",cn,tx);
        log.Parameters.Add("@actor",SqlDbType.NVarChar,200).Value=actor;
        log.Parameters.Add("@old",SqlDbType.NVarChar,30).Value=old.Code;
        log.Parameters.Add("@new",SqlDbType.NVarChar,30).Value=next.Code;
        log.Parameters.Add("@before",SqlDbType.NVarChar,-1).Value=JsonSerializer.Serialize(old);
        log.Parameters.Add("@after",SqlDbType.NVarChar,-1).Value=JsonSerializer.Serialize(next);
        await log.ExecuteNonQueryAsync(ct);
        await tx.CommitAsync(ct);
        return true;
    }
    public async Task<IReadOnlyList<WebmasterAudit>> GetAuditAsync(int page,CancellationToken ct)
    {
        await using var cn=new SqlConnection(connectionString);
        await cn.OpenAsync(ct);
        using var cmd=new SqlCommand($"SELECT AuditID,PreviousCode,NewCode,ChangedAtUtc FROM {Audit} ORDER BY AuditID DESC OFFSET @offset ROWS FETCH NEXT 6 ROWS ONLY",cn);
        cmd.Parameters.Add("@offset",SqlDbType.Int).Value=(Math.Clamp(page,1,1000000)-1)*5;
        using var r=await cmd.ExecuteReaderAsync(ct);
        var rows=new List<WebmasterAudit>();
        while(await r.ReadAsync(ct)) rows.Add(new(r.GetInt64(0),r.GetString(1),r.GetString(2),r.GetDateTime(3)));
        return rows;
    }
    public async Task<IReadOnlyList<WebmasterUser>> GetUsersAsync(string search,int page,CancellationToken ct)
    {
        await using var cn=new SqlConnection(connectionString);
        await cn.OpenAsync(ct);
        using var cmd=new SqlCommand("""
            SELECT UserID,Username,COALESCE(NULLIF(EmailAddress,N'0'),Email),FirstName,LastName,IsActive
            FROM dbo.ASKPEARLS_PORTAL_USER_LIST
            WHERE @search=N'' OR CHARINDEX(@search,COALESCE(Username,N''))>0
                OR CHARINDEX(@search,COALESCE(EmailAddress,N''))>0 OR CHARINDEX(@search,COALESCE(Email,N''))>0
                OR CHARINDEX(@search,CONCAT(FirstName,N' ',LastName))>0
            ORDER BY UserID DESC OFFSET @offset ROWS FETCH NEXT 6 ROWS ONLY
            """,cn);
        cmd.Parameters.Add("@search",SqlDbType.NVarChar,256).Value=search;
        cmd.Parameters.Add("@offset",SqlDbType.Int).Value=(Math.Clamp(page,1,1000000)-1)*5;
        using var r=await cmd.ExecuteReaderAsync(ct);
        var rows=new List<WebmasterUser>();
        while(await r.ReadAsync(ct)) rows.Add(new(r.GetInt64(0),r.IsDBNull(1)?null:r.GetString(1),r.IsDBNull(2)?null:r.GetString(2),r.IsDBNull(3)?null:r.GetString(3),r.IsDBNull(4)?null:r.GetString(4),r.IsDBNull(5)?null:r.GetBoolean(5)));
        return rows;
    }

    public async Task<IReadOnlyList<WebmasterSession>> GetSessionsAsync(long userId,int page,CancellationToken ct)
    {
        await using var cn=new SqlConnection(connectionString);
        await cn.OpenAsync(ct);
        using var cmd=new SqlCommand("""
            SELECT s.USessionID,s.LoginDate,s.LogoutDate,s.UpdatedAtUTC,s.IsActive
            FROM dbo.ASKPEARLS_PORTAL_USER_SESSION_LIST s
            JOIN dbo.ASKPEARLS_PORTAL_USER_LIST u ON u.UserID=@id AND
              ((NULLIF(NULLIF(u.OwnerUserTokenID,N''),N'0') IS NOT NULL AND s.OwnerUserTokenID=u.OwnerUserTokenID)
              OR ((u.OwnerUserTokenID IS NULL OR u.OwnerUserTokenID=N'') AND s.OwnerUserTokenID=CONVERT(nvarchar(30),u.UserID)))
            WHERE COALESCE(s.IsGuest,0)=0
            ORDER BY s.USessionID DESC OFFSET @offset ROWS FETCH NEXT 6 ROWS ONLY
            """,cn);
        cmd.Parameters.Add("@id",SqlDbType.BigInt).Value=userId;
        cmd.Parameters.Add("@offset",SqlDbType.Int).Value=(Math.Clamp(page,1,1000000)-1)*5;
        using var r=await cmd.ExecuteReaderAsync(ct);
        var rows=new List<WebmasterSession>();
        while(await r.ReadAsync(ct))rows.Add(new(r.GetInt64(0),r.IsDBNull(1)?null:r.GetDateTime(1),r.IsDBNull(2)?null:r.GetDateTime(2),r.IsDBNull(3)?null:r.GetDateTime(3),r.IsDBNull(4)?null:r.GetBoolean(4)));
        return rows;
    }
    public async Task<IReadOnlyList<WebmasterDraft>> GetDraftsAsync(int page,CancellationToken ct)
    {
        await using var cn=new SqlConnection(connectionString);
        await cn.OpenAsync(ct);
        using var cmd=new SqlCommand("SELECT DraftID,Channel,Subject,Body,CreatedAtUtc FROM dbo.ASKPEARLS_PORTAL_WEBMASTER_COMMUNICATION_DRAFT_LIST ORDER BY DraftID DESC OFFSET @offset ROWS FETCH NEXT 6 ROWS ONLY",cn);
        cmd.Parameters.Add("@offset",SqlDbType.Int).Value=(Math.Clamp(page,1,1000000)-1)*5;
        using var r=await cmd.ExecuteReaderAsync(ct);
        var rows=new List<WebmasterDraft>();
        while(await r.ReadAsync(ct)) rows.Add(new(r.GetInt64(0),r.GetString(1),r.GetString(2),r.GetString(3),r.GetDateTime(4)));
        return rows;
    }
    public async Task CreateDraftAsync(string channel,string subject,string body,string actor,CancellationToken ct)
    {
        if(channel is not ("broadcast" or "message" or "email" or "newsletter") || string.IsNullOrWhiteSpace(subject) || subject.Length>200 ||
           string.IsNullOrWhiteSpace(body) || body.Length>8000 || string.IsNullOrWhiteSpace(actor) || actor.Length>200)
            throw new ArgumentException("Invalid draft.");
        await using var cn=new SqlConnection(connectionString);
        await cn.OpenAsync(ct);
        using var cmd=new SqlCommand("INSERT INTO dbo.ASKPEARLS_PORTAL_WEBMASTER_COMMUNICATION_DRAFT_LIST(Channel,Subject,Body,ActorSubject) VALUES(@channel,@subject,@body,@actor)",cn);
        cmd.Parameters.Add("@channel",SqlDbType.NVarChar,30).Value=channel;
        cmd.Parameters.Add("@subject",SqlDbType.NVarChar,200).Value=subject;
        cmd.Parameters.Add("@body",SqlDbType.NVarChar,-1).Value=body;
        cmd.Parameters.Add("@actor",SqlDbType.NVarChar,200).Value=actor;
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
