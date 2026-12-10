using Dapper;
using Wauly_CRP.Data;
using Wauly_CRP.Models;
using static System.Runtime.InteropServices.JavaScript.JSType;

namespace Wauly_CRP.Services;

public class ApprovalBuildService
{
    private readonly DbConnectionFactory _dbFactory;

    public ApprovalBuildService(DbConnectionFactory dbFactory)
    {
        _dbFactory = dbFactory;
    }

    /// <summary>
    /// Team Member upload: inserts into approval_builds.
    /// </summary>
    public async Task<int> CreateApprovalBuildAsync(CreateApprovalBuildRequest request)
    {
        await using var conn = await _dbFactory.CreateConnectionAsync();

        const string sql = """
        INSERT INTO public.approval_builds
        (
            platform_id,
            version,
            release_type,
            file_name,
            file_path,
            release_notes_file_name,
            release_notes_file_path,
            status,
            uploaded_by,
            uploaded_by_role,
            uploaded_by_team,
            created_at
        )
        VALUES
        (
            @PlatformId,
            @Version,
            @ReleaseType,
            @FileName,
            @FilePath,
            @ReleaseNotesFileName,
            @ReleaseNotesFilePath,
            'Pending',
            @UploadedBy,
            @UploadedByRole,
            @UploadedByTeam,
            NOW()
        )
        RETURNING id;
        """;

        return await conn.ExecuteScalarAsync<int>(sql, request);
    }

    /// <summary>
    /// Team Admin direct upload: inserts directly into release_builds without approval.
    /// </summary>
    public async Task<int> CreateDirectReleaseBuildAsync(CreateApprovalBuildRequest request)
    {
        await using var conn = await _dbFactory.CreateConnectionAsync();

        const string sql = """
            INSERT INTO public.release_builds
            (
                platform_id,
                version,
                file_name,
                file_path,
                release_notes_file_name,
                release_notes_file_path,
                created_at
            )
            VALUES
            (
                @PlatformId,
                @Version,
                @FileName,
                @FilePath,
                @ReleaseNotesFileName,
                @ReleaseNotesFilePath,
                NOW()
            )
            RETURNING id;
            """;

        return await conn.ExecuteScalarAsync<int>(sql, request);
    }

    public async Task<IEnumerable<ApprovalBuild>> GetAllAsync(string? statusFilter = null)
    {
        await using var conn = await _dbFactory.CreateConnectionAsync();

        const string sql = """
            SELECT
                ab.id AS Id,
                ab.platform_id AS PlatformId,
                p.name AS PlatformName,
                ab.version AS Version,
                ab.file_name AS FileName,
                ab.file_path AS FilePath,
                ab.release_notes_file_name AS ReleaseNotesFileName,
                ab.release_notes_file_path AS ReleaseNotesFilePath,
                ab.status AS Status,
                ab.uploaded_by AS UploadedBy,
                ab.uploaded_by_role AS UploadedByRole,
                ab.uploaded_by_team AS UploadedByTeam,
                ab.rejection_reason AS RejectionReason,
                ab.approval_reason AS ApprovalReason,
                ab.created_at AS CreatedAt,
                COALESCE(NULLIF(ab.release_type, ''), 'Stable') AS ReleaseType,
                         approved_by AS ApprovedBy,
            approved_at AS ApprovedAt
            FROM public.approval_builds ab
            INNER JOIN public.platforms p ON p.id = ab.platform_id
            WHERE (@StatusFilter IS NULL OR @StatusFilter = '' OR ab.status = @StatusFilter)
            ORDER BY ab.created_at DESC, ab.id DESC;
            """;

        return await conn.QueryAsync<ApprovalBuild>(sql, new { StatusFilter = statusFilter });
    }

    public async Task<ApprovalBuild?> GetByIdAsync(int id)
    {
        await using var conn = await _dbFactory.CreateConnectionAsync();

        const string sql = """
            SELECT
                ab.id AS Id,
                ab.platform_id AS PlatformId,
                p.name AS PlatformName,
                ab.version AS Version,
                ab.file_name AS FileName,
                ab.file_path AS FilePath,
                ab.release_notes_file_name AS ReleaseNotesFileName,
                ab.release_notes_file_path AS ReleaseNotesFilePath,
                ab.status AS Status,
                ab.uploaded_by AS UploadedBy,
                ab.uploaded_by_role AS UploadedByRole,
                ab.uploaded_by_team AS UploadedByTeam,
                ab.rejection_reason AS RejectionReason,
                ab.approval_reason AS ApprovalReason,
                ab.created_at AS CreatedAt,
                COALESCE(NULLIF(ab.release_type, ''), 'Stable') AS ReleaseType,
             approved_by AS ApprovedBy,
            approved_at AS ApprovedAt
            FROM public.approval_builds ab
            INNER JOIN public.platforms p ON p.id = ab.platform_id
            WHERE ab.id = @Id;
            """;

        return await conn.QueryFirstOrDefaultAsync<ApprovalBuild>(sql, new { Id = id });
    }

    /// <summary>
    /// Copies the build to release_builds and updates the approval_builds row to status 'Approved' inside a transaction.
    /// </summary>
    //public async Task<bool> ApproveAndMoveToReleaseBuildsAsync(int approvalBuildId, string? approvalReason = null)
    //{
    //    await using var conn = await _dbFactory.CreateConnectionAsync();
    //    await using var tx = await conn.BeginTransactionAsync();

    //    var trimmedReason = string.IsNullOrWhiteSpace(approvalReason) ? null : approvalReason.Trim();

    //    const string insertReleaseSql = """
    //    INSERT INTO public.release_builds
    //    (
    //        platform_id,
    //        version,
    //        release_type,
    //        file_name,
    //        file_path,
    //        release_notes,
    //        approval_reason
    //    )
    //    SELECT
    //        platform_id,
    //        version,
    //        COALESCE(NULLIF(release_type, ''), 'Stable'),
    //        file_name,
    //        file_path,
    //        release_notes_file_path,
    //        @ApprovalReason
    //    FROM public.approval_builds
    //    WHERE id = @Id
    //      AND status <> 'Approved';
    //    """;

    //    var inserted = await conn.ExecuteAsync(
    //        insertReleaseSql,
    //        new { Id = approvalBuildId, ApprovalReason = trimmedReason },
    //        tx);

    //    if (inserted == 0)
    //    {
    //        await tx.RollbackAsync();
    //        return false;
    //    }

    //    const string markApprovedSql = """
    //    UPDATE public.approval_builds
    //    SET
    //        status = 'Approved',
    //        approval_reason = @ApprovalReason
    //    WHERE id = @Id;
    //    """;

    //    await conn.ExecuteAsync(
    //        markApprovedSql,
    //        new { Id = approvalBuildId, ApprovalReason = trimmedReason },
    //        tx);

    //    await tx.CommitAsync();
    //    return true;
    //}

    public async Task<bool> ApproveAndMoveToReleaseBuildsAsync(
    int approvalBuildId,
    string? approvalReason,
    string? approvedBy)
    {
        await using var conn = await _dbFactory.CreateConnectionAsync();
        await using var tx = await conn.BeginTransactionAsync();

        var trimmedReason = string.IsNullOrWhiteSpace(approvalReason)
            ? null
            : approvalReason.Trim();

        const string insertReleaseSql = """
    INSERT INTO public.release_builds
    (
        platform_id,
        version,
        release_type,
        file_name,
        file_path,
        release_notes,
        approval_reason
    )
    SELECT
        platform_id,
        version,
        COALESCE(NULLIF(release_type, ''), 'Stable'),
        file_name,
        file_path,
        release_notes_file_path,
        @ApprovalReason
    FROM public.approval_builds
    WHERE id = @Id
      AND status <> 'Approved';
    """;

        var inserted = await conn.ExecuteAsync(
            insertReleaseSql,
            new
            {
                Id = approvalBuildId,
                ApprovalReason = trimmedReason
            },
            tx);

        if (inserted == 0)
        {
            await tx.RollbackAsync();
            return false;
        }

        const string markApprovedSql = """
    UPDATE public.approval_builds
    SET
        status = 'Approved',
        approval_reason = @ApprovalReason,
        approved_by = @ApprovedBy,
        approved_at = NOW()
    WHERE id = @Id;
    """;

        await conn.ExecuteAsync(
            markApprovedSql,
            new
            {
                Id = approvalBuildId,
                ApprovalReason = trimmedReason,
                ApprovedBy = approvedBy
            },
            tx);

        await tx.CommitAsync();
        return true;
    }

    public async Task RejectBuildAsync(int approvalBuildId, string? reason,
    string? rejectedBy)
    {
        await using var conn = await _dbFactory.CreateConnectionAsync();

        const string sql = """
            UPDATE public.approval_builds
            SET
                status = 'Rejected',
                rejection_reason = @RejectionReason,
            approved_by = @RejectedBy,
                approved_at = NOW()
            WHERE id = @Id;
            """;

        await conn.ExecuteAsync(sql, new
        {
            Id = approvalBuildId,
            RejectionReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim(),
            ApprovedBy = rejectedBy
        });
    }
}
