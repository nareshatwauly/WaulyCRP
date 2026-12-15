using Azure.Storage.Blobs.Models;
using Azure.Storage.Blobs;
using Dapper;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.Configuration;
using Wauly_CRP.Data;
using Wauly_CRP.Models;
using Microsoft.Extensions.Logging;

namespace Wauly_CRP.Services;

public class FieldReportService
{
    private readonly DbConnectionFactory _dbConnectionFactory;
    private readonly BlobStorageService _blobStorageService;
    private readonly NotificationService _notificationService;
    private readonly ILogger<FieldReportService> _logger;
    private const int MaxScreenshots = 5;
    private const int MaxErrorLogs = 5;
    private const int MaxTotalAttachments = MaxScreenshots + MaxErrorLogs; // 10 total
    private const long MaxAttachmentSize = 10 * 1024 * 1024;

    private const int MaxResponsesPerReport = 10;

    private static readonly HashSet<string> ScreenshotExtensions =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ".png",
            ".jpg",
            ".jpeg"
        };

    private static readonly HashSet<string> ErrorLogExtensions =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ".zip",
            ".txt",
            ".pdf"
        };

    private static readonly HashSet<string> AllowedExtensions =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ".png",
            ".jpg",
            ".jpeg",
            ".zip",
            ".txt",
            ".pdf"
        };

    public FieldReportService(
        DbConnectionFactory dbConnectionFactory,
        BlobStorageService blobStorageService,
        NotificationService notificationService, ILogger<FieldReportService> logger)
    {
        _dbConnectionFactory = dbConnectionFactory;
        _blobStorageService = blobStorageService;
        _notificationService = notificationService;
        _logger = logger;

    }

    // ---------------------------------------------------------
    // BUILD INFORMATION
    // ---------------------------------------------------------

    public async Task<FieldReportBuildInfo?> GetBuildInfoAsync(int buildId)
    {
        await using var connection =
            await _dbConnectionFactory.CreateConnectionAsync();

        const string sql = """
            SELECT
                rb.id AS BuildId,
                rb.platform_id AS PlatformId,
                p.name AS PlatformName,
                rb.version AS Version,
                rb.release_type AS ReleaseType,
                rb.uploaded_at
            FROM release_builds rb
            INNER JOIN platforms p
                ON p.id = rb.platform_id
            WHERE rb.id = @BuildId
            """;

        return await connection.QuerySingleOrDefaultAsync<FieldReportBuildInfo>(
            sql,
            new { BuildId = buildId });
    }

    // ---------------------------------------------------------
    // REPORT COUNTS
    // ---------------------------------------------------------

    public async Task<int> GetReportCountAsync(int buildId)
    {
        await using var connection =
            await _dbConnectionFactory.CreateConnectionAsync();

        const string sql = """
            SELECT COUNT(*)
            FROM field_reports
            WHERE release_build_id = @BuildId
            """;

        return await connection.ExecuteScalarAsync<int>(
            sql,
            new { BuildId = buildId });
    }

    public async Task<Dictionary<int, int>> GetReportCountsAsync(
        IEnumerable<int> buildIds)
    {
        var ids = buildIds.Distinct().ToArray();

        if (ids.Length == 0)
            return new Dictionary<int, int>();

        await using var connection =
            await _dbConnectionFactory.CreateConnectionAsync();

        const string sql = """
            SELECT
                release_build_id AS BuildId,
                COUNT(*) AS ReportCount
            FROM field_reports
            WHERE release_build_id = ANY(@BuildIds)
            GROUP BY release_build_id
            """;

        var results = await connection.QueryAsync<ReportCountResult>(
            sql,
            new { BuildIds = ids });

        return results.ToDictionary(
            x => x.BuildId,
            x => x.ReportCount);
    }

    // ---------------------------------------------------------
    // REPORT LIST
    // ---------------------------------------------------------

    public async Task<List<FieldReport>> GetReportsByBuildAsync(int buildId)
    {
        await using var connection =
            await _dbConnectionFactory.CreateConnectionAsync();

        const string sql = """
            SELECT
                fr.id AS Id,
                fr.release_build_id AS ReleaseBuildId,
                p.name AS PlatformName,
                rb.version AS Version,
                rb.release_type AS ReleaseType,
                fr.customer_name AS CustomerName,
                fr.hardware_model AS HardwareModel,
                fr.soc_identifier AS SocIdentifier,
                fr.panel_identifier AS PanelIdentifier,
                fr.display_hardware_identifier AS DisplayHardwareIdentifier,
                fr.issue_description AS IssueDescription,
                fr.created_at AS CreatedAt,
                fr.severity AS Severity,
                fr.status AS Status,
                COUNT(fra.id)::int AS AttachmentCount

            FROM field_reports fr
            INNER JOIN release_builds rb
                ON rb.id = fr.release_build_id
            INNER JOIN platforms p
                ON p.id = rb.platform_id
            LEFT JOIN field_report_attachments fra
                ON fra.field_report_id = fr.id
            WHERE fr.release_build_id = @BuildId
            GROUP BY
                fr.id,
                fr.release_build_id,
                p.name,
                rb.version,
                rb.release_type,
                fr.customer_name,
                fr.hardware_model,
                fr.soc_identifier,
                fr.panel_identifier,
                fr.display_hardware_identifier,
                fr.issue_description,
                fr.created_at,
                fr.severity,
                fr.status
            ORDER BY fr.created_at DESC
            """;

        var reports = await connection.QueryAsync<FieldReport>(
            sql,
            new { BuildId = buildId });

        return reports.ToList();
    }

    // ---------------------------------------------------------
    // REPORT DETAILS
    // ---------------------------------------------------------

    public async Task<FieldReportDetails?> GetReportDetailsAsync(int reportId)
    {
        await using var connection =
            await _dbConnectionFactory.CreateConnectionAsync();

        const string reportSql = """
            SELECT
                fr.id AS Id,
                fr.release_build_id AS ReleaseBuildId,
                p.name AS PlatformName,
                rb.version AS Version,
                rb.release_type AS ReleaseType,
                fr.customer_name AS CustomerName,
                fr.hardware_model AS HardwareModel,
                fr.soc_identifier AS SocIdentifier,
                fr.panel_identifier AS PanelIdentifier,
                fr.display_hardware_identifier AS DisplayHardwareIdentifier,
                fr.issue_description AS IssueDescription,
                fr.created_at AS CreatedAt,
                (
                    SELECT COUNT(*)::int
                    FROM field_report_attachments fra
                    WHERE fra.field_report_id = fr.id
                ) AS AttachmentCount
            FROM field_reports fr
            INNER JOIN release_builds rb
                ON rb.id = fr.release_build_id
            INNER JOIN platforms p
                ON p.id = rb.platform_id
            WHERE fr.id = @ReportId
            """;

        var report = await connection.QuerySingleOrDefaultAsync<FieldReport>(
            reportSql,
            new { ReportId = reportId });

        if (report == null)
            return null;

        const string attachmentSql = """
            SELECT
                id AS Id,
                field_report_id AS FieldReportId,
                file_name AS FileName,
                file_path AS FilePath,
                uploaded_at AS UploadedAt
            FROM field_report_attachments
            WHERE field_report_id = @ReportId
            ORDER BY uploaded_at
            """;

        var attachments =
            await connection.QueryAsync<FieldReportAttachment>(
                attachmentSql,
                new { ReportId = reportId });

        return new FieldReportDetails
        {
            Report = report,
            Attachments = attachments.ToList()
        };
    }

    // ---------------------------------------------------------
    // CREATE FIELD REPORT
    // ---------------------------------------------------------

    public async Task<int> CreateReportAsync(
    FieldReport report,
    IReadOnlyList<(string Name, string ContentType, byte[] Content)> attachments)
    {
        if (report == null)
            throw new ArgumentNullException(nameof(report));

        attachments ??= Array.Empty<(string Name, string ContentType, byte[] Content)>();

        // Required field validation
        if (string.IsNullOrWhiteSpace(report.CustomerName))
            throw new InvalidOperationException(
                "Customer / Account Name is required.");

        if (report.CustomerName.Trim().Length > 150)
            throw new InvalidOperationException(
                "Customer / Account Name cannot exceed 150 characters.");

        if (string.IsNullOrWhiteSpace(report.IssueDescription))
            throw new InvalidOperationException(
                "Issue Description is required.");

        // Total attachment count validation (max 5 screenshots + max 5 error logs = 10)
        if (attachments.Count > MaxTotalAttachments)
            throw new InvalidOperationException(
                $"Maximum {MaxTotalAttachments} total files are allowed ({MaxScreenshots} screenshots and {MaxErrorLogs} error logs).");

        // Per-type count and file validation
        int screenshotCount = 0;
        int errorLogCount = 0;

        foreach (var file in attachments)
        {
            if (string.IsNullOrWhiteSpace(file.Name) ||
                file.Content == null ||
                file.Content.Length <= 0)
            {
                throw new InvalidOperationException(
                    "An invalid file was selected.");
            }

            var extension = Path.GetExtension(file.Name);

            if (!AllowedExtensions.Contains(extension))
            {
                throw new InvalidOperationException(
                    $"Invalid attachment file: {file.Name}. " +
                    "Screenshots must be PNG, JPG or JPEG; error logs must be ZIP, TXT or PDF.");
            }

            if (file.Content.Length > MaxAttachmentSize)
            {
                throw new InvalidOperationException(
                    $"{file.Name} exceeds the 10 MB limit.");
            }

            if (ScreenshotExtensions.Contains(extension))
            {
                screenshotCount++;
                if (screenshotCount > MaxScreenshots)
                    throw new InvalidOperationException(
                        $"Maximum {MaxScreenshots} screenshots are allowed.");
            }
            else if (ErrorLogExtensions.Contains(extension))
            {
                errorLogCount++;
                if (errorLogCount > MaxErrorLogs)
                    throw new InvalidOperationException(
                        $"Maximum {MaxErrorLogs} error log files are allowed.");
            }
        }

        await using var connection =
            await _dbConnectionFactory.CreateConnectionAsync();

        await using var transaction =
            await connection.BeginTransactionAsync();

        var uploadedBlobNames = new List<string>();

        try
        {
            // Ensure build exists
            const string buildCheckSql = """
                SELECT COUNT(*)
                FROM release_builds
                WHERE id = @BuildId
                """;

            var buildExists = await connection.ExecuteScalarAsync<int>(
                buildCheckSql,
                new { BuildId = report.ReleaseBuildId },
                transaction);

            if (buildExists == 0)
                throw new InvalidOperationException(
                    "The selected build does not exist.");

            // Insert report
            const string insertReportSql = """
                INSERT INTO field_reports
                (
                    release_build_id,
                    customer_name,
                    hardware_model,
                    soc_identifier,
                    panel_identifier,
                    display_hardware_identifier,
                    issue_description,
                    severity
                )
                VALUES
                (
                    @ReleaseBuildId,
                    @CustomerName,
                    @HardwareModel,
                    @SocIdentifier,
                    @PanelIdentifier,
                    @DisplayHardwareIdentifier,
                    @IssueDescription,
                    @Severity
                )
                RETURNING id
                """;

            var reportId = await connection.ExecuteScalarAsync<int>(
                insertReportSql,
                new
                {
                    report.ReleaseBuildId,
                    CustomerName = report.CustomerName.Trim(),
                    HardwareModel = report.HardwareModel?.Trim(),
                    SocIdentifier = report.SocIdentifier?.Trim(),
                    PanelIdentifier = report.PanelIdentifier?.Trim(),
                    DisplayHardwareIdentifier =
                        report.DisplayHardwareIdentifier?.Trim(),
                    IssueDescription = report.IssueDescription.Trim(),
                    severity = report.Severity.ToString()
                },
                transaction);

            // Upload attachments to Blob Storage
            foreach (var file in attachments)
            {
                var safeFileName = SanitizeFileName(file.Name);

                var blobName =
                    $"FieldReports/{Guid.NewGuid():N}_{safeFileName}";

                await using var fileStream =
                    new MemoryStream(file.Content);

                var contentType = GetContentType(
                    Path.GetExtension(file.Name));

                var blobUrl = await _blobStorageService.UploadAsync(
                    blobName,
                    fileStream,
                    contentType);

                uploadedBlobNames.Add(blobName);

                // Insert attachment metadata
                const string insertAttachmentSql = """
                    INSERT INTO field_report_attachments
                    (
                        field_report_id,
                        file_name,
                        file_path
                    )
                    VALUES
                    (
                        @FieldReportId,
                        @FileName,
                        @FilePath
                    )
                    """;

                await connection.ExecuteAsync(
                    insertAttachmentSql,
                    new
                    {
                        FieldReportId = reportId,
                        FileName = file.Name,
                        FilePath = blobUrl
                    },
                    transaction);
            }

            await transaction.CommitAsync();

            // Create notification for TechTeam
            try
            {
                await _notificationService.CreateTeamNotificationAsync(
                    recipientTeam: "TechTeam",
                    title: "New Field Report",
                    message: $"A new issue has been reported by {report.CustomerName}.",
                    notificationType: "FieldReportCreated",
                    referenceId: reportId,
                    severity: report.Severity);
            }
            catch (Exception ex)
            {
                // Log notification failure.
                // Do not fail the already-saved Field Report.
            }

            return reportId;
        }
        catch
        {
            try
            {
                await transaction.RollbackAsync();
            }
            catch
            {
                // Preserve the original exception.
            }

            // Cleanup uploaded blobs if DB transaction fails
            foreach (var blobName in uploadedBlobNames)
            {
                try
                {
                    await _blobStorageService.DeleteAsync(blobName);
                }
                catch
                {
                    // Best-effort cleanup.
                }
            }

            throw;
        }
    }

    // ---------------------------------------------------------
    // ATTACHMENT DOWNLOAD METADATA
    // ---------------------------------------------------------

    public async Task<FieldReportAttachmentDownload?>
        GetAttachmentAsync(int attachmentId)
    {
        await using var connection =
            await _dbConnectionFactory.CreateConnectionAsync();

        const string sql = """
            SELECT
                id AS Id,
                field_report_id AS FieldReportId,
                file_name AS FileName,
                file_path AS FilePath
            FROM field_report_attachments
            WHERE id = @AttachmentId
            """;

        return await connection.QuerySingleOrDefaultAsync
            <FieldReportAttachmentDownload>(
                sql,
                new { AttachmentId = attachmentId });
    }

    // ---------------------------------------------------------
    // HELPERS
    // ---------------------------------------------------------

    private static string SanitizeFileName(string fileName)
    {
        var name = Path.GetFileName(fileName);

        foreach (var invalidChar in Path.GetInvalidFileNameChars())
        {
            name = name.Replace(invalidChar, '_');
        }

        return name;
    }

    private static string GetContentType(string extension)
    {
        return extension.ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".jpg" => "image/jpeg",
            ".jpeg" => "image/jpeg",
            ".zip" => "application/zip",
            ".txt" => "text/plain",
            ".pdf" => "application/pdf",
            _ => "application/octet-stream"
        };
    }

    private class ReportCountResult
    {
        public int BuildId { get; set; }
        public int ReportCount { get; set; }
    }

    private static readonly string[] AllowedStatuses =
    {
        "Open",
        "In Progress",
        "Resolved",
        "Closed"
    };

    //public async Task<int> SaveResponseAsync(
    //    FieldReportResponseInput input,
    //    string respondedBy)
    //{
    //    if (input.FieldReportId <= 0)
    //        throw new ArgumentException("Invalid field report.");

    //    if (string.IsNullOrWhiteSpace(input.Comments))
    //        throw new ArgumentException("Response comments are required.");

    //    if (string.IsNullOrWhiteSpace(respondedBy))
    //        throw new ArgumentException("Responded by is required.");

    //    if (!AllowedStatuses.Contains(input.Status))
    //        throw new ArgumentException("Invalid issue status.");

    //    await using var connection =
    //        await _dbConnectionFactory.CreateConnectionAsync();

    //    await using var transaction =
    //        await connection.BeginTransactionAsync();

    //    try
    //    {
    //        // Lock the parent report row.
    //        // This prevents concurrent submissions from exceeding the limit.
    //        var reportId = await connection.QuerySingleOrDefaultAsync<dynamic>(
    //            """
    //        SELECT id
    //        FROM public.field_reports
    //        WHERE id = @ReportId
    //        FOR UPDATE;
    //        """,
    //            new { ReportId = input.FieldReportId },
    //            transaction);

    //        if (reportId == null)
    //            throw new InvalidOperationException("Field report not found.");
    //        string reportSeverity = reportId.severity?.ToString() ?? "Low";
    //        var responseCount = await connection.ExecuteScalarAsync<int>(
    //            """
    //        SELECT COUNT(*)
    //        FROM public.field_report_responses
    //        WHERE field_report_id = @ReportId;
    //        """,
    //            new { ReportId = input.FieldReportId },
    //            transaction);

    //        if (responseCount >= MaxResponsesPerReport)
    //        {
    //            throw new InvalidOperationException(
    //                "Maximum conversation limit reached for this field report.");
    //        }

    //        var responseId = await connection.ExecuteScalarAsync<int>(
    //            """
    //        INSERT INTO public.field_report_responses
    //        (
    //            field_report_id,
    //            status,
    //            comments,
    //            responded_by
    //        )
    //        VALUES
    //        (
    //            @ReportId,
    //            @Status,
    //            @Comments,
    //            @RespondedBy
    //        )
    //        RETURNING id;
    //        """,
    //            new
    //            {
    //                ReportId = input.FieldReportId,
    //                input.Status,
    //                Comments = input.Comments.Trim(),
    //                RespondedBy = respondedBy.Trim()
    //            },
    //            transaction);

    //        await connection.ExecuteAsync(
    //            """
    //        UPDATE public.field_reports
    //        SET status = @Status
    //        WHERE id = @ReportId;
    //        """,
    //            new
    //            {
    //                input.Status,
    //                ReportId = input.FieldReportId
    //            },
    //            transaction);

    //        await transaction.CommitAsync();


    //        // Notify OperationTeam after the response is successfully saved.
    //        try
    //        {
    //            await _notificationService.CreateTeamNotificationAsync(
    //                recipientTeam: "OperationTeam",
    //                title: "Field Report Updated",
    //                message: $"TechTeam has responded to Field Report #{input.FieldReportId}.",
    //                notificationType: "FieldReportResponse",
    //                referenceId: input.FieldReportId,
    //                severity: reportSeverity
    //            );
    //        }
    //        catch (Exception ex)
    //        {
    //            // Log the notification failure.
    //            // Do not fail the response that has already been saved.
    //        }

    //        return responseId;
    //    }
    //    catch
    //    {
    //        await transaction.RollbackAsync();
    //        throw;
    //    }
    //}

    public async Task<int> SaveResponseAsync(
    FieldReportResponseInput input,
    string respondedBy,
    string respondingTeam,
    int currentUserId)
    {
        if (input.FieldReportId <= 0)
            throw new ArgumentException("Invalid field report.");

        if (string.IsNullOrWhiteSpace(input.Comments))
            throw new ArgumentException("Response comments are required.");

        if (string.IsNullOrWhiteSpace(respondedBy))
            throw new ArgumentException("Responded by is required.");

        if (respondingTeam != "TechTeam" &&
            respondingTeam != "OperationTeam")
            throw new ArgumentException("Invalid responding team.");

        if (!AllowedStatuses.Contains(input.Status))
            throw new ArgumentException("Invalid issue status.");

        await using var connection =
            await _dbConnectionFactory.CreateConnectionAsync();

        await using var transaction =
            await connection.BeginTransactionAsync();

        try
        {
            // Lock parent report and retrieve severity.
            var report = await connection.QuerySingleOrDefaultAsync<dynamic>(
                """
            SELECT id, COALESCE(severity, 'Low') AS severity
                FROM public.field_reports
                WHERE id = @ReportId
                FOR UPDATE;
                """,
                new { ReportId = input.FieldReportId },
                transaction);

            if (report == null)
                throw new InvalidOperationException(
                    "Field report not found.");

            string reportSeverity =
                Convert.ToString(report.severity) ?? "Low";

            // Check response limit.
            var responseCount = await connection.ExecuteScalarAsync<int>(
                """
                SELECT COUNT(*)
                FROM public.field_report_responses
                WHERE field_report_id = @ReportId;
                """,
                new { ReportId = input.FieldReportId },
                transaction);

            if (responseCount >= MaxResponsesPerReport)
            {
                throw new InvalidOperationException(
                    "Maximum conversation limit reached for this field report.");
            }

            // Insert response.
            var responseId = await connection.ExecuteScalarAsync<int>(
                """
                INSERT INTO public.field_report_responses
                (
                    field_report_id,
                    status,
                    comments,
                    responded_by
                )
                VALUES
                (
                    @ReportId,
                    @Status,
                    @Comments,
                    @RespondedBy
                )
                RETURNING id;
                """,
                new
                {
                    ReportId = input.FieldReportId,
                    input.Status,
                    Comments = input.Comments.Trim(),
                    RespondedBy = respondedBy.Trim()
                },
                transaction);

            // Update parent report status.
            await connection.ExecuteAsync(
                """
                UPDATE public.field_reports
                SET status = @Status
                WHERE id = @ReportId;
                """,
                new
                {
                    input.Status,
                    ReportId = input.FieldReportId
                },
                transaction);

            // Commit response transaction.
            await transaction.CommitAsync();

            // Notify the opposite team.
            string recipientTeam =
                respondingTeam == "TechTeam"
                    ? "OperationTeam"
                    : "TechTeam";

            try
            {
                await _notificationService.CreateTeamNotificationAsync(
                    recipientTeam: recipientTeam,
                    title: "Field Report Updated",
                    message: $"{respondingTeam} has responded to Field Report #{input.FieldReportId}.",
                    notificationType: "FieldReportResponse",
                    referenceId: input.FieldReportId,
                    severity: reportSeverity,
                    excludeUserId: currentUserId
                );
            }
            catch (Exception ex)
            {
                // Notification failure should not affect saved response.
                _logger.LogError(
                    ex,
                    "Failed to create notification for Field Report {ReportId}",
                    input.FieldReportId);
            }

            return responseId;
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task<List<FieldReportResponse>>
        GetResponsesByReportAsync(int reportId)
    {
        await using var connection =
            await _dbConnectionFactory.CreateConnectionAsync();

        const string sql = """
            SELECT
                id AS Id,
                field_report_id AS FieldReportId,
                status AS Status,
                comments AS Comments,
                responded_by AS RespondedBy,
                created_at AS CreatedAt
            FROM public.field_report_responses
            WHERE field_report_id = @ReportId
            ORDER BY created_at DESC, id DESC;
            """;

        var responses = (await connection.QueryAsync<FieldReportResponse>(
            sql, new { ReportId = reportId })).ToList();

        if (responses.Count == 0)
            return responses;

        var responseIds = responses.Select(x => x.Id).ToArray();

        const string attachmentSql = """
            SELECT
                id AS Id,
                response_id AS ResponseId,
                file_name AS FileName,
                file_path AS FilePath,
                content_type AS ContentType,
                uploaded_at AS UploadedAt
            FROM public.field_report_response_attachments
            WHERE response_id = ANY(@ResponseIds)
            ORDER BY uploaded_at;
            """;

        var attachments =
            await connection.QueryAsync<FieldReportResponseAttachment>(
                attachmentSql,
                new { ResponseIds = responseIds });

        var attachmentLookup = attachments
            .GroupBy(x => x.ResponseId)
            .ToDictionary(x => x.Key, x => x.ToList());

        foreach (var response in responses)
        {
            if (attachmentLookup.TryGetValue(
                response.Id, out var items))
            {
                response.Attachments = items;
            }
        }

        return responses;
    }

    public async Task<int> GetResponseCountAsync(int reportId)
    {
        await using var connection =
            await _dbConnectionFactory.CreateConnectionAsync();

        return await connection.ExecuteScalarAsync<int>(
            """
            SELECT COUNT(*)
            FROM public.field_report_responses
            WHERE field_report_id = @ReportId;
            """,
            new { ReportId = reportId });
    }

    public async Task UploadResponseAttachmentAsync(
    int responseId,
    IBrowserFile file)
    {
        if (responseId <= 0)
            throw new ArgumentException("Invalid response ID.");

        if (file == null || file.Size == 0)
            throw new InvalidOperationException("Invalid attachment.");

        const long maxFileSize = 5 * 1024 * 1024;

        if (file.Size > maxFileSize)
            throw new InvalidOperationException(
                "Attachment size cannot exceed 5 MB.");

        var allowedTypes = new[]
        {
            "image/png",
            "image/jpeg",
            "image/webp"
        };

        if (!allowedTypes.Contains(file.ContentType))
            throw new InvalidOperationException(
                "Only PNG, JPEG and WEBP files are allowed.");

        var extension = Path.GetExtension(file.Name);

        var blobName =
            $"field-report-responses/{responseId}/{Guid.NewGuid()}{extension}";

        string blobUrl;

        try
        {
            await using var stream =
                file.OpenReadStream(maxFileSize);

            // Upload using existing BlobStorageService
            blobUrl = await _blobStorageService.UploadAsync(
                blobName,
                stream,
                file.ContentType);
        }
        catch (Exception ex)
        {
            throw new Exception(
                $"Failed to upload attachment {file.Name}: {ex.Message}", ex);
        }

        try
        {
            using var connection =
                await _dbConnectionFactory.CreateConnectionAsync();

            const string sql = @"
                INSERT INTO field_report_response_attachments
                (
                    response_id,
                    file_name,
                    file_path,
                    content_type,
                    uploaded_at
                )
                VALUES
                (
                    @ResponseId,
                    @FileName,
                    @FilePath,
                    @ContentType,
                    NOW()
                );";

            await connection.ExecuteAsync(sql, new
            {
                ResponseId = responseId,
                FileName = Path.GetFileName(file.Name),
                FilePath = blobUrl,
                ContentType = file.ContentType
            });
        }
        catch
        {
            // Delete uploaded blob if database insertion fails
            await _blobStorageService.DeleteAsync(blobName);
            throw;
        }
    }

    public async Task<FieldReportResponseAttachment?>
    GetResponseAttachmentByIdAsync(int attachmentId)
    {
        using var connection =
            await _dbConnectionFactory.CreateConnectionAsync();

        const string sql = @"
            SELECT
                id AS Id,
                response_id AS ResponseId,
                file_name AS FileName,
                file_path AS FilePath,
                content_type AS ContentType,
                uploaded_at AS UploadedAt
            FROM field_report_response_attachments
            WHERE id = @AttachmentId;";

        return await connection.QueryFirstOrDefaultAsync
            <FieldReportResponseAttachment>(
                sql,
                new { AttachmentId = attachmentId });
    }
}