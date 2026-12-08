using Dapper;
using Wauly_CRP.Data;
using Wauly_CRP.Models;

namespace Wauly_CRP.Services;

public class PlatformService
{
    private readonly DbConnectionFactory _dbConnectionFactory;

    public PlatformService(DbConnectionFactory dbConnectionFactory)
    {
        _dbConnectionFactory = dbConnectionFactory;
    }

    public async Task<List<Platform>> GetPlatformsAsync()
    {
        const string sql = @"
            SELECT
                id AS Id,
                name AS Name,
                file_extension AS FileExtension,
                is_active AS IsActive
            FROM platforms
            WHERE is_active = TRUE
            ORDER BY id;";

        await using var connection =
            await _dbConnectionFactory.CreateConnectionAsync();

        var result = await connection.QueryAsync<Platform>(sql);

        return result.ToList();
    }

    public async Task<IEnumerable<Platform>> GetAllAsync()
    {
        await using var connection =
            await _dbConnectionFactory.CreateConnectionAsync();
        const string sql = """
            SELECT id AS Id,
                   name AS Name,
                   file_extension AS FileExtension,
                   is_active AS IsActive
            FROM public.platforms
            ORDER BY id;
            """;
        return await connection.QueryAsync<Platform>(sql);
    }

    public async Task<int> CreateAsync(Platform platform)
    {
        await using var connection =
             await _dbConnectionFactory.CreateConnectionAsync();
        const string sql = """
            INSERT INTO public.platforms (name, file_extension, is_active)
            VALUES (@Name, @FileExtension, @IsActive)
            RETURNING id;
            """;
        return await connection.ExecuteScalarAsync<int>(sql, platform);
    }

    public async Task<bool> UpdateAsync(Platform platform)
    {
        await using var connection =
            await _dbConnectionFactory.CreateConnectionAsync();
        const string sql = """
            UPDATE public.platforms
            SET name = @Name,
                file_extension = @FileExtension,
                is_active = @IsActive
            WHERE id = @Id;
            """;
        var rows = await connection.ExecuteAsync(sql, platform);
        return rows > 0;
    }

    public async Task DeleteAsync(int id)
    {
        await using var connection =
            await _dbConnectionFactory.CreateConnectionAsync();
        const string sql = "DELETE FROM public.platforms WHERE id = @Id;";
        await connection.ExecuteAsync(sql, new { Id = id });
    }

}