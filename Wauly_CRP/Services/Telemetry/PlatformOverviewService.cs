using Dapper;
using Wauly_CRP.Data;
using Wauly_CRP.Models.Telemetry;

namespace Wauly_CRP.Services.Telemetry;

public sealed class PlatformOverviewService
{
    private readonly TelemetryDbConnectionFactory _connectionFactory;

    public PlatformOverviewService(
        TelemetryDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public async Task<IReadOnlyList<PlatformCrashSummaryDto>>
        GetPlatformCrashSummaryAsync(
            CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT
                platform AS Platform,
                COUNT(*) AS TotalCrashes
            FROM telemetry.crash_reports
            GROUP BY platform
            ORDER BY COUNT(*) DESC;
            """;

        await using var connection =
            await _connectionFactory.CreateConnectionAsync(
                cancellationToken);

        var result = await connection.QueryAsync<PlatformCrashSummaryDto>(
            new CommandDefinition(
                sql,
                cancellationToken: cancellationToken));

        return result.ToList();
    }

    public async Task<CrashStabilitySummaryDto> GetCrashStabilitySummaryAsync(
    CancellationToken cancellationToken = default)
    {
        const string sql = """
        SELECT
            COUNT(*) AS TotalCrashes,
            COUNT(DISTINCT device_id) AS AffectedDevices
        FROM telemetry.crash_reports;
        """;

        await using var connection =
            await _connectionFactory.CreateConnectionAsync(cancellationToken);

        return await connection.QuerySingleAsync<CrashStabilitySummaryDto>(
            new CommandDefinition(
                sql,
                cancellationToken: cancellationToken));
    }
}