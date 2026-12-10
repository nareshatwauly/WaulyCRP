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
                h.id AS Id,
                h.user_id AS UserId,
                h.downloaded_by AS DownloadedBy,
                COALESCE(u.team, CASE WHEN LOWER(h.downloaded_by) LIKE '%operation%' THEN 'OperationTeam' ELSE NULL END) AS Team,
                h.user_role AS UserRole,
                h.build_id AS BuildId,
                h.build_version AS BuildVersion,
                h.platform_id AS PlatformId,
                h.platform_name AS PlatformName,
                h.downloaded_at AS DownloadedAt
            FROM public.build_download_history h
            LEFT JOIN public.users u ON u.id = h.user_id
            """;

        if (operationsTeamOnly)
        {
            sql += " WHERE LOWER(COALESCE(user_role, '')) LIKE '%operation%'";
        }

        sql += " ORDER BY downloaded_at DESC, id DESC;";

        return await conn.QueryAsync<BuildDownloadHistory>(sql);
    }

    public async Task<bool> HasDownloadedAsync(int userId, int buildId)
    {
        await using var conn = await _dbFactory.CreateConnectionAsync();

        const string sql = """
        SELECT EXISTS (
            SELECT 1
            FROM public.build_download_history
            WHERE user_id = @UserId
              AND build_id = @BuildId
        );
        """;

        return await conn.ExecuteScalarAsync<bool>(
            sql,
            new
            {
                UserId = userId,
                BuildId = buildId
            });
    }
}