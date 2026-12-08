namespace Wauly_CRP.Models;

public class ReleaseBuild
{
    public int Id { get; set; }
    public int PlatformId { get; set; }

    public string PlatformName { get; set; } = string.Empty;
    public string FileExtension { get; set; } = string.Empty;

    public string Version { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;
    public string FilePath { get; set; } = string.Empty;

    public string? ReleaseNotes { get; set; }
    public string ReleaseType { get; set; } = "Stable";
    public string Status { get; set; } = "Active";

    public DateTime UploadedAt { get; set; }
}