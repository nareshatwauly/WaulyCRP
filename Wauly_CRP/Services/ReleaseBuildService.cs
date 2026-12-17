using Dapper;
using Microsoft.AspNetCore.Components.Forms;
using Wauly_CRP.Data;

namespace Wauly_CRP.Services;

public class ReleaseBuildService
{
    private readonly DbConnectionFactory _dbConnectionFactory;
    private readonly BlobStorageService _blobStorageService;

    private const long MaxFileSize = 100 * 1024 * 1024; // 100 MB
    private const long MaxReleaseNotesFileSize = 10 * 1024 * 1024; // 10 MB

    private static readonly string[] AllowedReleaseNotesExtensions =
    {
        ".txt",
        ".doc",
        ".docx",
        ".pdf"
    };

    public ReleaseBuildService(
        DbConnectionFactory dbConnectionFactory,
        BlobStorageService blobStorageService)
    {
        _dbConnectionFactory = dbConnectionFactory;
        _blobStorageService = blobStorageService;
    }

    // Get latest release ID by Version and Platform (ordered by uploaded_at DESC)
    public async Task<GetReleaseIdResponse?> GetLatestReleaseIdAsync(
        GetReleaseIdRequest request,
        CancellationToken cancellationToken = default)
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
                rb.uploaded_at AS "UploadedAt",
                rb.release_type AS "ReleaseType"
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
            await _dbConnectionFactory.CreateConnectionAsync(cancellationToken);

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

    // Upload build and mandatory Release Notes attachment to Azure Blob Storage
    public async Task UploadBuildAsync(
        int platformId,
        string version,
        IBrowserFile releaseNotesFile,
        string releaseType,
        IBrowserFile file)
    {
        // Validate build file
        if (file == null || file.Size == 0)
            throw new Exception("Please select a build file.");

        if (file.Size > MaxFileSize)
            throw new Exception("File size cannot exceed 100 MB.");

        // Validate mandatory Release Notes attachment
        if (releaseNotesFile == null)
            throw new Exception("Please select a Release Notes file.");

        if (releaseNotesFile.Size == 0)
            throw new Exception("Release Notes file is empty.");

        if (releaseNotesFile.Size > MaxReleaseNotesFileSize)
            throw new Exception("Release Notes file cannot exceed 10 MB.");

        var notesExtension =
            Path.GetExtension(releaseNotesFile.Name).ToLowerInvariant();

        if (!AllowedReleaseNotesExtensions.Contains(notesExtension))
        {
            throw new Exception(
                "Release Notes must be a .txt, .doc, .docx, or .pdf file.");
        }

        version = version.Trim();

        await using var connection =
            await _dbConnectionFactory.CreateConnectionAsync();

        // Get selected platform
        var platform = await connection.QuerySingleOrDefaultAsync<PlatformInfo>(
            """
            SELECT
                id AS Id,
                name AS Name,
                file_extension AS FileExtension
            FROM platforms
            WHERE id = @PlatformId
              AND is_active = TRUE
            """,
            new { PlatformId = platformId });

        if (platform == null)
            throw new Exception("Invalid or inactive platform.");

        // Validate build file extension
        var extension = Path.GetExtension(file.Name).ToLowerInvariant();

        if (extension != platform.FileExtension.ToLowerInvariant())
        {
            throw new Exception(
                $"Selected platform requires {platform.FileExtension} file.");
        }

        // Validate version format
        if (!Version.TryParse(version, out var newVersion))
            throw new Exception("Enter a valid version (example: 1.0.9).");

        // Get latest version for this platform
        var latestVersionString =
            await connection.QueryFirstOrDefaultAsync<string>(
                """
                SELECT version
                FROM release_builds
                WHERE platform_id = @PlatformId
                ORDER BY uploaded_at DESC
                LIMIT 1
                """,
                new { PlatformId = platformId });

        if (!string.IsNullOrWhiteSpace(latestVersionString))
        {
            if (!Version.TryParse(latestVersionString, out var latestVersion))
                throw new Exception("Existing version format is invalid.");

            if (newVersion <= latestVersion)
            {
                throw new Exception(
                    $"Version must be greater than the latest version ({latestVersionString}).");
            }
        }

        // Get platform-specific folder name
        var platformFolder = GetPlatformFolder(platform.Name);

        // Keep original build file name safely
        var safeFileName = Path.GetFileName(file.Name);

        // Generate build Blob name
        var buildBlobName = GetBlobName(
            platformFolder,
            version,
            safeFileName);

        // Generate mandatory Release Notes Blob name
        var releaseNotesFileName = $"releasenotes{notesExtension}";

        var releaseNotesBlobName =
            $"ReleaseNotes/{platformFolder}/{version}/{releaseNotesFileName}";

        string? buildBlobUrl = null;
        string? releaseNotesBlobUrl = null;

        try
        {
            // Upload build file to Azure Blob Storage
            await using var fileStream =
                file.OpenReadStream(MaxFileSize);

            buildBlobUrl = await _blobStorageService.UploadAsync(
                buildBlobName,
                fileStream,
                string.IsNullOrWhiteSpace(file.ContentType)
                    ? "application/octet-stream"
                    : file.ContentType);

            // Upload mandatory Release Notes attachment
            await using var releaseNotesStream =
                releaseNotesFile.OpenReadStream(MaxReleaseNotesFileSize);

            releaseNotesBlobUrl =
                await _blobStorageService.UploadAsync(
                    releaseNotesBlobName,
                    releaseNotesStream,
                    GetReleaseNotesContentType(notesExtension));

            // Save build metadata in PostgreSQL
            await connection.ExecuteAsync(
                """
                INSERT INTO release_builds
                (
                    platform_id,
                    version,
                    file_name,
                    file_path,
                    release_notes,
                    release_type,
                    status
                )
                VALUES
                (
                    @PlatformId,
                    @Version,
                    @FileName,
                    @FilePath,
                    @ReleaseNotes,
                    @ReleaseType,
                    'Active'
                )
                """,
                new
                {
                    PlatformId = platformId,
                    Version = version,
                    FileName = safeFileName,

                    // Store build Blob URL
                    FilePath = buildBlobUrl,

                    // Store mandatory Release Notes Blob URL
                    ReleaseNotes = releaseNotesBlobUrl,

                    ReleaseType = releaseType
                });
        }
        catch
        {
            // Cleanup Release Notes Blob if uploaded
            if (!string.IsNullOrWhiteSpace(releaseNotesBlobUrl))
            {
                try
                {
                    await _blobStorageService.DeleteAsync(
                        releaseNotesBlobName);
                }
                catch
                {
                    // Do not mask the original exception.
                }
            }

            // Cleanup build Blob if uploaded
            if (!string.IsNullOrWhiteSpace(buildBlobUrl))
            {
                try
                {
                    await _blobStorageService.DeleteAsync(
                        buildBlobName);
                }
                catch
                {
                    // Do not mask the original exception.
                }
            }

            throw;
        }
    }

    // Retrieve Release Notes attachment from Azure Blob Storage
    public async Task<(Stream FileStream, string FileName)?>
        GetReleaseNotesDownloadAsync(int buildId)
    {
        await using var connection =
            await _dbConnectionFactory.CreateConnectionAsync();

        var releaseNotesUrl =
            await connection.QueryFirstOrDefaultAsync<string>(
                """
                SELECT release_notes
                FROM release_builds
                WHERE id = @BuildId
                """,
                new { BuildId = buildId });

        if (string.IsNullOrWhiteSpace(releaseNotesUrl))
            return null;

        // Retrieve Release Notes file from Blob Storage
        var fileStream =
            await _blobStorageService.DownloadAsync(releaseNotesUrl);

        if (fileStream == null)
            return null;

        string fileName;

        if (Uri.TryCreate(
                releaseNotesUrl,
                UriKind.Absolute,
                out var uri))
        {
            fileName = Path.GetFileName(
                Uri.UnescapeDataString(uri.AbsolutePath));
        }
        else
        {
            fileName = Path.GetFileName(releaseNotesUrl);
        }

        return (fileStream, fileName);
    }

    // Retrieve build file from Azure Blob Storage for download
    public async Task<(Stream FileStream, string FileName)?>
        GetBuildDownloadAsync(int buildId)
    {
        await using var connection =
            await _dbConnectionFactory.CreateConnectionAsync();

        var build = await connection.QueryFirstOrDefaultAsync<BuildFileInfo>(
            """
            SELECT
                file_path AS FilePath,
                file_name AS FileName
            FROM release_builds
            WHERE id = @BuildId
            """,
            new { BuildId = buildId });

        if (build == null)
            return null;

        if (string.IsNullOrWhiteSpace(build.FilePath))
            return null;

        // Retrieve file stream from Azure Blob Storage
        var fileStream =
            await _blobStorageService.DownloadAsync(build.FilePath);

        if (fileStream == null)
            return null;

        return (
            fileStream,
            Path.GetFileName(build.FileName)
        );
    }

    // Generate build Blob name
    private static string GetBlobName(
        string platformFolder,
        string version,
        string fileName)
    {
        return $"Releases/{platformFolder}/{version}/{fileName}";
    }

    // Get Release Notes content type
    private static string GetReleaseNotesContentType(string extension)
    {
        return extension.ToLowerInvariant() switch
        {
            ".txt" => "text/plain",
            ".doc" => "application/msword",
            ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            ".pdf" => "application/pdf",
            _ => "application/octet-stream"
        };
    }

    // Convert database platform names to folder names
    private static string GetPlatformFolder(string platformName)
    {
        return platformName.Trim().ToLowerInvariant() switch
        {
            "android" => "Android",
            "lg webos" => "LGWebOS",
            "samsung tizen" => "SamsungTizen",
            "windows" => "Windows",

            _ => throw new Exception(
                $"Unsupported platform: {platformName}")
        };
    }

    private class PlatformInfo
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";

        public string FileExtension { get; set; } = "";
    }

    private class BuildFileInfo
    {
        public string FilePath { get; set; } = "";

        public string FileName { get; set; } = "";
    }
}