using Npgsql;

namespace Wauly_CRP.Data;

public class DbConnectionFactory
{
    private readonly NpgsqlDataSource _dataSource;

    public DbConnectionFactory(NpgsqlDataSource dataSource)
    {
        _dataSource = dataSource;
    }

    public async Task<NpgsqlConnection> CreateConnectionAsync()
    {
        return await _dataSource.OpenConnectionAsync();
    }
}