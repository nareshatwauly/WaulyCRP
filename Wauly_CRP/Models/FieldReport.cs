namespace Wauly_CRP.Models;

public class FieldReport
{
    public int Id { get; set; }

    public int ReleaseBuildId { get; set; }

    public string PlatformName { get; set; } = string.Empty;

    public string Version { get; set; } = string.Empty;

    public string ReleaseType { get; set; } = string.Empty;

    public string CustomerName { get; set; } = string.Empty;

    public string? HardwareModel { get; set; }

    public string? SocIdentifier { get; set; }

    public string? PanelIdentifier { get; set; }

    public string? DisplayHardwareIdentifier { get; set; }

    public string IssueDescription { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }

    public int AttachmentCount { get; set; }

    public string Severity { get; set; } = "Medium";
    public string Status { get; set; } = "Open";
}