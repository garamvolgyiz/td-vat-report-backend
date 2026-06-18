using Npgsql;

namespace VatReport.Api.Services;

public sealed class PostgresDatabaseReadinessCheck(NpgsqlDataSource dataSource, ILogger<PostgresDatabaseReadinessCheck> logger) : IDatabaseReadinessCheck
{
    public async Task<bool> IsHealthyAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
            await using var command = new NpgsqlCommand("select 1", connection);
            _ = await command.ExecuteScalarAsync(cancellationToken);
            return true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "Database readiness check failed.");
            return false;
        }
    }
}
