using Dapper;
using Wauly_CRP.Data;
using Wauly_CRP.Models;

namespace Wauly_CRP.Services;

public class BuildDownloadService
{
    private readonly DbConnectionFactory _dbFactory;

    public BuildDownloadService(DbConnectionFactory dbFactory)
    {
        _dbFactory = dbFactory;
    }

    public async Task LogDownloadAsync(BuildDownloadHistory entry)
    {
        using var conn = await _dbFactory.CreateConnectionAsync();

        const string sql = """
            INSERT INTO public.build_download_history
            (
                user_id,
                downloaded_by,
                user_role,
                build_id,
                build_version,
                platform_id,
                platform_name,
                downloaded_at
            )
            VALUES
            (
                @UserId,
                @DownloadedBy,
                @UserRole,
                @BuildId,
                @BuildVersion,
                @PlatformId,
                @PlatformName,
                @DownloadedAt
            );
            """;

        entry.DownloadedAt = entry.DownloadedAt == default ? DateTime.UtcNow : entry.DownloadedAt;
        await conn.ExecuteAsync(sql, entry);
    }

    public async Task<IEnumerable<BuildDownloadHistory>> GetDownloadHistoryAsync(bool operationsTeamOnly = false)
    {
        using var conn = await _dbFactory.CreateConnectionAsync();

        var sql = """
            SELECT
                id AS Id,
                user_id AS UserId,
                downloaded_by AS DownloadedBy,
                user_role AS UserRole,
                build_id AS BuildId,
                build_version AS BuildVersion,
                platform_id AS PlatformId,
                platform_name AS PlatformName,
                downloaded_at AS DownloadedAt
            FROM public.build_download_history
            """;

        if (operationsTeamOnly)
        {
            sql += " WHERE LOWER(COALESCE(user_role, '')) LIKE '%operation%'";
        }

        sql += " ORDER BY downloaded_at DESC, id DESC;";

        return await conn.QueryAsync<BuildDownloadHistory>(sql);
    }
}