using Dapper;
using Npgsql;
using Wauly_CRP.Data;
using Wauly_CRP.Models;

namespace Wauly_CRP.Services;

public class HardwareDetailService
{
    private readonly DbConnectionFactory _dbConnectionFactory;

    public HardwareDetailService(DbConnectionFactory dbConnectionFactory)
    {
        _dbConnectionFactory = dbConnectionFactory;
    }

    public async Task<List<HardwareDetail>> GetAllAsync()
    {
        const string sql = """
            SELECT
                hd.id AS Id,
                hd.hardware_model AS HardwareModel,
                hd.display_hardware_identifier AS DisplayHardwareIdentifier,
                hd.platform_id AS PlatformId,
                p.name AS PlatformName,
                hd.manufacturer AS Manufacturer,
                hd.specifications AS Specifications,
                hd.is_active AS IsActive,
                hd.created_at AS CreatedAt,
                hd.updated_at AS UpdatedAt
            FROM public.hardware_details hd
            LEFT JOIN public.platforms p ON p.id = hd.platform_id
            ORDER BY hd.id DESC;
            """;

        await using var connection = await _dbConnectionFactory.CreateConnectionAsync();
        var rows = await connection.QueryAsync<HardwareDetail>(sql);
        return rows.ToList();
    }

    public async Task<List<HardwareDetail>> GetActiveAsync()
    {
        const string sql = """
            SELECT
                hd.id AS Id,
                hd.hardware_model AS HardwareModel,
                hd.display_hardware_identifier AS DisplayHardwareIdentifier,
                hd.platform_id AS PlatformId,
                p.name AS PlatformName,
                hd.manufacturer AS Manufacturer,
                hd.specifications AS Specifications,
                hd.is_active AS IsActive,
                hd.created_at AS CreatedAt,
                hd.updated_at AS UpdatedAt
            FROM public.hardware_details hd
            LEFT JOIN public.platforms p ON p.id = hd.platform_id
            WHERE hd.is_active = TRUE
            ORDER BY hd.hardware_model, hd.display_hardware_identifier;
            """;

        await using var connection = await _dbConnectionFactory.CreateConnectionAsync();
        var rows = await connection.QueryAsync<HardwareDetail>(sql);
        return rows.ToList();
    }

    public async Task<bool> ExistsByHardwareModelAsync(string hardwareModel, int? excludeId = null)
    {
        var trimmedModel = hardwareModel.Trim();
        if (string.IsNullOrWhiteSpace(trimmedModel))
            return false;

        const string sql = """
            SELECT EXISTS (
                SELECT 1
                FROM public.hardware_details
                WHERE LOWER(TRIM(hardware_model)) = LOWER(@HardwareModel)
                  AND (@ExcludeId IS NULL OR id <> @ExcludeId)
            );
            """;

        await using var connection = await _dbConnectionFactory.CreateConnectionAsync();
        return await connection.ExecuteScalarAsync<bool>(sql, new
        {
            HardwareModel = trimmedModel,
            ExcludeId = excludeId
        });
    }

    public async Task<int> CreateAsync(HardwareDetail item)
    {
        var hardwareModel = item.HardwareModel.Trim();

        if (await ExistsByHardwareModelAsync(hardwareModel))
        {
            throw new InvalidOperationException(
                $"A hardware detail with Hardware Model '{hardwareModel}' already exists.");
        }

        const string sql = """
            INSERT INTO public.hardware_details
                (hardware_model, display_hardware_identifier, platform_id, manufacturer, specifications, is_active, created_at)
            VALUES
                (@HardwareModel, @DisplayHardwareIdentifier, @PlatformId, @Manufacturer, @Specifications, @IsActive, CURRENT_TIMESTAMP)
            RETURNING id;
            """;

        try
        {
            await using var connection = await _dbConnectionFactory.CreateConnectionAsync();
            return await connection.ExecuteScalarAsync<int>(sql, new
            {
                HardwareModel = hardwareModel,
                DisplayHardwareIdentifier = item.DisplayHardwareIdentifier.Trim(),
                item.PlatformId,
                Manufacturer = string.IsNullOrWhiteSpace(item.Manufacturer) ? null : item.Manufacturer.Trim(),
                Specifications = string.IsNullOrWhiteSpace(item.Specifications) ? null : item.Specifications.Trim(),
                item.IsActive
            });
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            throw new InvalidOperationException(
                $"A hardware detail with Hardware Model '{hardwareModel}' already exists.");
        }
    }

    public async Task<bool> UpdateAsync(HardwareDetail item)
    {
        var hardwareModel = item.HardwareModel.Trim();

        if (await ExistsByHardwareModelAsync(hardwareModel, item.Id))
        {
            throw new InvalidOperationException(
                $"A hardware detail with Hardware Model '{hardwareModel}' already exists.");
        }

        const string sql = """
            UPDATE public.hardware_details
            SET
                hardware_model = @HardwareModel,
                display_hardware_identifier = @DisplayHardwareIdentifier,
                platform_id = @PlatformId,
                manufacturer = @Manufacturer,
                specifications = @Specifications,
                is_active = @IsActive,
                updated_at = CURRENT_TIMESTAMP
            WHERE id = @Id;
            """;

        try
        {
            await using var connection = await _dbConnectionFactory.CreateConnectionAsync();
            var rows = await connection.ExecuteAsync(sql, new
            {
                item.Id,
                HardwareModel = hardwareModel,
                DisplayHardwareIdentifier = item.DisplayHardwareIdentifier.Trim(),
                item.PlatformId,
                Manufacturer = string.IsNullOrWhiteSpace(item.Manufacturer) ? null : item.Manufacturer.Trim(),
                Specifications = string.IsNullOrWhiteSpace(item.Specifications) ? null : item.Specifications.Trim(),
                item.IsActive
            });

            return rows > 0;
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            throw new InvalidOperationException(
                $"A hardware detail with Hardware Model '{hardwareModel}' already exists.");
        }
    }

    public async Task<bool> DeleteAsync(int id)
    {
        const string sql = "DELETE FROM public.hardware_details WHERE id = @Id;";
        await using var connection = await _dbConnectionFactory.CreateConnectionAsync();
        var rows = await connection.ExecuteAsync(sql, new { Id = id });
        return rows > 0;
    }
}