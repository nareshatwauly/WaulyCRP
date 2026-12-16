
using System.Text.Json;
using Dapper;
using Npgsql;
using Wauly_CRP.Data;
using Wauly_CRP.Models.Telemetry;

namespace Wauly_CRP.Services.Telemetry;

public enum CrashSaveResult
{
    Inserted,
    Duplicate
}

public sealed class CrashTelemetryService
{
    private readonly TelemetryDbConnectionFactory _connectionFactory;

    private static readonly JsonSerializerOptions JsonOptions =
        new(JsonSerializerDefaults.Web);

    public CrashTelemetryService(
        TelemetryDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    // Existing single-crash functionality retained.
    public async Task<CrashSaveResult> SaveCrashAsync(
        CrashReportRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Exception);

        await using var connection =
            await _connectionFactory.CreateConnectionAsync(
                cancellationToken);

        await using var transaction =
            await connection.BeginTransactionAsync(cancellationToken);

        var registered = await RegisterCrashAsync(
            connection,
            transaction,
            request.CrashId,
            cancellationToken);

        if (!registered)
        {
            await transaction.CommitAsync(cancellationToken);
            return CrashSaveResult.Duplicate;
        }

        await InsertCrashAsync(
            connection,
            transaction,
            request,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return CrashSaveResult.Inserted;
    }

    // Batch processing with batch idempotency and per-crash deduplication.
    public async Task<CrashBatchResponse> ProcessBatchAsync(
     CrashBatchRequest request,
     CancellationToken cancellationToken,
     string? submittedBy = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Crashes);

        if (request.BatchId == Guid.Empty)
            throw new ArgumentException("BatchId is required.");

        if (string.IsNullOrWhiteSpace(request.DeviceId))
            throw new ArgumentException("DeviceId is required.");

        await using var connection =
            await _connectionFactory.CreateConnectionAsync(
                cancellationToken);

        await using var transaction =
            await connection.BeginTransactionAsync(cancellationToken);

        // BatchId is globally unique. Concurrent requests using the
        // same BatchId serialize on this unique constraint.
        const string registerBatchSql = """
            INSERT INTO telemetry.crash_ingestion_batches
            (
                batch_id,
                device_id,
                total_count
            )
            VALUES
            (
                @BatchId,
                @DeviceId,
                @TotalCount
            )
            ON CONFLICT(batch_id) DO NOTHING
            RETURNING batch_id;
            """;

        var registeredBatchId =
            await connection.QuerySingleOrDefaultAsync<Guid?>(
                new CommandDefinition(
                    registerBatchSql,
                    new
                    {
                        request.BatchId,
                        request.DeviceId,
                        TotalCount = request.Crashes.Count
                    },
                    transaction,
                    cancellationToken: cancellationToken));

        if (registeredBatchId is null)
        {
            const string existingBatchSql = """
    SELECT
        device_id AS "DeviceId",
        response_json::text AS "ResponseJson"
    FROM telemetry.crash_ingestion_batches
    WHERE batch_id = @BatchId;
    """;

            var existingBatch =
                await connection.QuerySingleAsync<ExistingBatch>(
                    new CommandDefinition(
                        existingBatchSql,
                        new { request.BatchId },
                        transaction,
                        cancellationToken: cancellationToken));

            // Do not allow the same idempotency key to be reused
            // for another device or a different payload envelope.
            if (!string.Equals(
                    existingBatch.DeviceId,
                    request.DeviceId,
                    StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    "BatchId has already been used by another device.");
            }

            if (string.IsNullOrWhiteSpace(existingBatch.ResponseJson))
            {
                throw new InvalidOperationException(
                    "Previously registered batch has no stored response.");
            }

            var replay =
                JsonSerializer.Deserialize<CrashBatchResponse>(
                    existingBatch.ResponseJson,
                    JsonOptions)
                ?? throw new InvalidOperationException(
                    "Stored batch response could not be deserialized.");

            replay.Replay = true;

            await transaction.CommitAsync(cancellationToken);

            return replay;
        }

        var response = new CrashBatchResponse
        {
            BatchId = request.BatchId,
            Replay = false
        };

        for (var index = 0; index < request.Crashes.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var item = request.Crashes[index];

            if (item is null)
            {
                response.Rejected++;

                var nullResult = new CrashBatchItemResult
                {
                    ItemIndex = index,
                    Status = "rejected",
                    Message = "Crash report cannot be null."
                };

                response.Results.Add(nullResult);

                await InsertBatchItemAsync(
                    connection,
                    transaction,
                    request.BatchId,
                    index,
                    null,
                    "rejected",
                    nullResult.Message,
                    cancellationToken);

                continue;
            }

            // Batch-level DeviceId is authoritative.
            var crash = new CrashReportRequest
            {
                CrashId = item.CrashId,
                DeviceId = request.DeviceId,
                ReleaseId = item.ReleaseId,
                AppVersion = item.AppVersion,
                Platform = item.Platform,
                OccurredAt = item.OccurredAt,
                Exception = item.Exception,
                DeviceState = item.DeviceState,
                Breadcrumbs = item.Breadcrumbs
            };

            var validationErrors =
                CrashReportValidator.Validate(crash);

            if (validationErrors.Count > 0)
            {
                response.Rejected++;

                var rejectedResult = new CrashBatchItemResult
                {
                    CrashId = crash.CrashId,
                    ItemIndex = index,
                    Status = "rejected",
                    Message = "Validation failed.",
                    Errors = validationErrors
                };

                response.Results.Add(rejectedResult);

                await InsertBatchItemAsync(
                    connection,
                    transaction,
                    request.BatchId,
                    index,
                    crash.CrashId,
                    "rejected",
                    rejectedResult.Message,
                    cancellationToken);

                continue;
            }

            await ExecuteSqlAsync(
                connection,
                transaction,
                "SAVEPOINT crash_item",
                cancellationToken);

            try
            {
                var registeredCrash = await RegisterCrashAsync(
                    connection,
                    transaction,
                    crash.CrashId,
                    cancellationToken);

                if (!registeredCrash)
                {
                    await ExecuteSqlAsync(
                        connection,
                        transaction,
                        "RELEASE SAVEPOINT crash_item",
                        cancellationToken);

                    response.Duplicates++;

                    var duplicateResult =
                        new CrashBatchItemResult
                        {
                            CrashId = crash.CrashId,
                            ItemIndex = index,
                            Status = "duplicate",
                            Message =
                                "Crash report was already received."
                        };

                    response.Results.Add(duplicateResult);

                    await InsertBatchItemAsync(
                        connection,
                        transaction,
                        request.BatchId,
                        index,
                        crash.CrashId,
                        "duplicate",
                        duplicateResult.Message,
                        cancellationToken);

                    continue;
                }

                await InsertCrashAsync(
                    connection,
                    transaction,
                    crash,
                    cancellationToken);

                await ExecuteSqlAsync(
                    connection,
                    transaction,
                    "RELEASE SAVEPOINT crash_item",
                    cancellationToken);

                response.Accepted++;

                var acceptedResult = new CrashBatchItemResult
                {
                    CrashId = crash.CrashId,
                    ItemIndex = index,
                    Status = "accepted",
                    Message = "Crash report stored."
                };

                response.Results.Add(acceptedResult);

                await InsertBatchItemAsync(
                    connection,
                    transaction,
                    request.BatchId,
                    index,
                    crash.CrashId,
                    "accepted",
                    acceptedResult.Message,
                    cancellationToken);
            }
            catch (PostgresException ex)
                when (ex.SqlState == PostgresErrorCodes.ForeignKeyViolation)
            {
                await ExecuteSqlAsync(
                    connection,
                    transaction,
                    "ROLLBACK TO SAVEPOINT crash_item",
                    cancellationToken);

                await ExecuteSqlAsync(
                    connection,
                    transaction,
                    "RELEASE SAVEPOINT crash_item",
                    cancellationToken);

                response.Rejected++;

                var fkRejectedResult =
                    new CrashBatchItemResult
                    {
                        CrashId = crash.CrashId,
                        ItemIndex = index,
                        Status = "rejected",
                        Message =
                            "The specified ReleaseId does not exist."
                    };

                response.Results.Add(fkRejectedResult);

                await InsertBatchItemAsync(
                    connection,
                    transaction,
                    request.BatchId,
                    index,
                    crash.CrashId,
                    "rejected",
                    fkRejectedResult.Message,
                    cancellationToken);
            }
        }

        // Store exact response in the same transaction as batch records.
        const string updateBatchSql = """
            UPDATE telemetry.crash_ingestion_batches
            SET
                accepted_count = @Accepted,
                duplicate_count = @Duplicates,
                rejected_count = @Rejected,
                response_json = CAST(@ResponseJson AS JSONB)
            WHERE batch_id = @BatchId;
            """;

        var serializedResponse =
            JsonSerializer.Serialize(response, JsonOptions);

        await connection.ExecuteAsync(
            new CommandDefinition(
                updateBatchSql,
                new
                {
                    response.Accepted,
                    response.Duplicates,
                    response.Rejected,
                    ResponseJson = serializedResponse,
                    request.BatchId
                },
                transaction,
                cancellationToken: cancellationToken));

        await transaction.CommitAsync(cancellationToken);

        return response;
    }

    private static async Task<bool> RegisterCrashAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Guid crashId,
        CancellationToken cancellationToken)
    {
        const string sql = """
            INSERT INTO telemetry.crash_ingestion_registry
            (
                crash_id,
                first_received_at
            )
            VALUES
            (
                @CrashId,
                NOW()
            )
            ON CONFLICT(crash_id) DO NOTHING
            RETURNING crash_id;
            """;

        var registeredId =
            await connection.QuerySingleOrDefaultAsync<Guid?>(
                new CommandDefinition(
                    sql,
                    new { CrashId = crashId },
                    transaction,
                    cancellationToken: cancellationToken));

        return registeredId.HasValue;
    }

    private static async Task InsertCrashAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        CrashReportRequest request,
        CancellationToken cancellationToken)
    {
        const string insertSql = """
            INSERT INTO telemetry.crash_reports
            (
                crash_id,
                device_id,
                release_id,
                app_version,
                platform,
                occurred_at,
                received_at,
                exception,
                device_state,
                breadcrumbs
            )
            VALUES
            (
                @CrashId,
                @DeviceId,
                @ReleaseId,
                @AppVersion,
                @Platform,
                @OccurredAt,
                NOW(),
                CAST(@Exception AS JSONB),
                CAST(@DeviceState AS JSONB),
                CAST(@Breadcrumbs AS JSONB)
            );
            """;

        var parameters = new
        {
            request.CrashId,
            request.DeviceId,
            request.ReleaseId,
            request.AppVersion,
            request.Platform,
            OccurredAt = request.OccurredAt.ToUniversalTime(),

            Exception = JsonSerializer.Serialize(
                request.Exception,
                JsonOptions),

            DeviceState = request.DeviceState is null
                ? null
                : JsonSerializer.Serialize(
                    request.DeviceState,
                    JsonOptions),

            Breadcrumbs = request.Breadcrumbs is null
                ? null
                : JsonSerializer.Serialize(
                    request.Breadcrumbs,
                    JsonOptions)
        };

        await connection.ExecuteAsync(
            new CommandDefinition(
                insertSql,
                parameters,
                transaction,
                cancellationToken: cancellationToken));
    }

    private static async Task InsertBatchItemAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Guid batchId,
        int itemIndex,
        Guid? crashId,
        string status,
        string? message,
        CancellationToken cancellationToken)
    {
        const string sql = """
            INSERT INTO telemetry.crash_ingestion_batch_items
            (
                batch_id,
                item_index,
                crash_id,
                status,
                message
            )
            VALUES
            (
                @BatchId,
                @ItemIndex,
                @CrashId,
                @Status,
                @Message
            );
            """;

        await connection.ExecuteAsync(
            new CommandDefinition(
                sql,
                new
                {
                    BatchId = batchId,
                    ItemIndex = itemIndex,
                    CrashId = crashId,
                    Status = status,
                    Message = message
                },
                transaction,
                cancellationToken: cancellationToken));
    }

    private static async Task ExecuteSqlAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        string sql,
        CancellationToken cancellationToken)
    {
        await connection.ExecuteAsync(
            new CommandDefinition(
                sql,
                transaction: transaction,
                cancellationToken: cancellationToken));
    }

    private sealed class ExistingBatch
    {
        public string DeviceId { get; set; } = string.Empty;

        public string? ResponseJson { get; set; }
    }

    public async Task<GetReleaseIdResponse?> GetLatestReleaseIdAsync(
    GetReleaseIdRequest request,
    CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (string.IsNullOrWhiteSpace(request.Version))
            throw new ArgumentException("Version is required.", nameof(request));

        if (string.IsNullOrWhiteSpace(request.Platform))
            throw new ArgumentException("Platform is required.", nameof(request));

        const string sql = """
        SELECT
            rb.id AS "ReleaseId",
            rb.version AS "Version",
            p.name AS "Platform",
            rb.uploaded_at AS "UploadedAt"
        FROM public.release_builds rb
        INNER JOIN public.platforms p
            ON p.id = rb.platform_id
        WHERE TRIM(rb.version) = TRIM(@Version)
          AND LOWER(TRIM(p.name)) = LOWER(TRIM(@Platform))
          AND p.is_active = TRUE
        ORDER BY rb.uploaded_at DESC, rb.id DESC
        LIMIT 1;
        """;

        await using var connection =
            await _connectionFactory.CreateConnectionAsync(cancellationToken);

        return await connection.QueryFirstOrDefaultAsync<GetReleaseIdResponse>(
            new CommandDefinition(
                sql,
                new
                {
                    Version = request.Version.Trim(),
                    Platform = request.Platform.Trim()
                },
                cancellationToken: cancellationToken));
    }
}
