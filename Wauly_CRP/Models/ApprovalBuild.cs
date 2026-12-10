namespace Wauly_CRP.Models;

public class ApprovalBuild
{
    public int Id { get; set; }
    public int PlatformId { get; set; }
    public string PlatformName { get; set; } = string.Empty;
    public string Version { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;
    public string FilePath { get; set; } = string.Empty;
    public string? ReleaseNotesFileName { get; set; }
    public string? ReleaseNotesFilePath { get; set; }
    public string Status { get; set; } = "Pending";
    public string UploadedBy { get; set; } = string.Empty;
    public string? UploadedByRole { get; set; }
    public string? UploadedByTeam { get; set; }
    public string? RejectionReason { get; set; }
    public DateTime CreatedAt { get; set; }
    public string ReleaseType { get; set; } = "Stable";
    public string? ApprovalReason { get; set; }

    public string? ApprovedBy { get; set; }

    public DateTime? ApprovedAt { get; set; }
}

public class CreateApprovalBuildRequest
{
    public int PlatformId { get; set; }
    public string Version { get; set; } = string.Empty;
    public string ReleaseType { get; set; } = "Stable";
    public string FileName { get; set; } = string.Empty;
    public string FilePath { get; set; } = string.Empty;
    public string? ReleaseNotesFileName { get; set; }
    public string? ReleaseNotesFilePath { get; set; }
    public string UploadedBy { get; set; } = string.Empty;
    public string? UploadedByRole { get; set; }
    public string? UploadedByTeam { get; set; }
}