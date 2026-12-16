using Npgsql;

namespace Wauly_CRP.Data;

public sealed class TelemetryDbConnectionFactory : IAsyncDisposable
{
    private readonly NpgsqlDataSource _dataSource;

    public TelemetryDbConnectionFactory(IConfiguration configuration)
    {
        var connectionString =
            configuration.GetConnectionString("TelemetryConnection")
            ?? throw new InvalidOperationException(
                "TelemetryConnection is not configured.");

        _dataSource = NpgsqlDataSource.Create(connectionString);
    }

    public ValueTask<NpgsqlConnection> CreateConnectionAsync(
        CancellationToken cancellationToken = default)
    {
        return _dataSource.OpenConnectionAsync(cancellationToken);
    }

    public ValueTask DisposeAsync()
    {
        return _dataSource.DisposeAsync();
    }
}