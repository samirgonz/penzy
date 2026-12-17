using Azure.Core;
using Azure.Identity;
using Microsoft.Data.SqlClient;
using Penzy.Api.Errors;

namespace Penzy.Api.Data;

/// <summary>
/// Opens connections to Azure SQL with an Entra token; there is no password anywhere.
/// In Azure the API signs in as its user-assigned managed identity (AZURE_CLIENT_ID);
/// on a developer machine, as whoever is signed in to az, Visual Studio or VS Code.
/// </summary>
public sealed class SqlConnectionFactory
{
    private static readonly TokenRequestContext SqlScope = new(["https://database.windows.net/.default"]);

    private readonly string? _connectionString;
    private readonly TokenCredential? _credential;

    public SqlConnectionFactory(IConfiguration config)
    {
        // A full connection string (with its own credentials) wins, e.g. for a local SQL container.
        var explicitConnectionString = config.GetConnectionString("Penzy");
        if (!string.IsNullOrWhiteSpace(explicitConnectionString))
        {
            _connectionString = explicitConnectionString;
            return;
        }

        var server = config["SQL_SERVER"];
        var database = config["SQL_DATABASE"];
        if (string.IsNullOrWhiteSpace(server) || string.IsNullOrWhiteSpace(database)) return;

        _connectionString = new SqlConnectionStringBuilder
        {
            DataSource = $"tcp:{server},1433",
            InitialCatalog = database,
            Encrypt = SqlConnectionEncryptOption.Mandatory,
            TrustServerCertificate = false,
            // The serverless database pauses when idle; resuming takes up to a minute.
            ConnectTimeout = 90,
            ConnectRetryCount = 3,
        }.ConnectionString;

        var clientId = config["AZURE_CLIENT_ID"];
        _credential = string.IsNullOrWhiteSpace(clientId)
            ? new DefaultAzureCredential()
            : new ManagedIdentityCredential(ManagedIdentityId.FromUserAssignedClientId(clientId));
    }

    public SqlConnection Create()
    {
        if (_connectionString is null)
            throw new ApiException(StatusCodes.Status503ServiceUnavailable, "database_not_configured",
                "The database connection isn't configured (SQL_SERVER and SQL_DATABASE).");

        var connection = new SqlConnection(_connectionString);
        if (_credential is { } credential)
        {
            // Azure.Identity caches the token and renews it before it expires.
            connection.AccessTokenCallback = async (_, cancellationToken) =>
            {
                var token = await credential.GetTokenAsync(SqlScope, cancellationToken);
                return new SqlAuthenticationToken(token.Token, token.ExpiresOn);
            };
        }
        return connection;
    }
}
