using AskPearlsCS_DOMAIN.app_Service;
using Microsoft.Data.SqlClient;

namespace AskPearlsCS_DAL.app_Repository;

public interface IPortalStatus_Repository
{
    Task<PortalStatus?> GetAsync(CancellationToken cancellationToken = default);
}

// A read-only query works with the existing database-first model without
// altering DBContextModel or requiring an EF migration.
public sealed class PortalStatus_Repository(string? connectionString) : IPortalStatus_Repository
{
    public async Task<PortalStatus?> GetAsync(CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException("The ASKPEARLSDB connection string is missing.");

        var options = new SqlConnectionStringBuilder(connectionString)
        {
            ConnectTimeout = 5
        };
        await using var connection = new SqlConnection(options.ConnectionString);
        await connection.OpenAsync(cancellationToken);

        await using var command = connection.CreateCommand();
        command.CommandTimeout = 5;
        command.CommandText = """
            SELECT PortalStatusCode, MaintenanceTitle, MaintenanceMessage, MaintenanceEndAtUtc
            FROM dbo.ASKPEARLS_PORTAL_APPLICATION_STATUS_LIST
            WHERE PortalStatusID = 1;
            """;

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
            return null;

        return new PortalStatus(
            reader.GetString(0),
            reader.IsDBNull(1) ? null : reader.GetString(1),
            reader.IsDBNull(2) ? null : reader.GetString(2),
            reader.IsDBNull(3) ? null : DateTime.SpecifyKind(reader.GetDateTime(3), DateTimeKind.Utc));
    }
}
