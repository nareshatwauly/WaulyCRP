namespace Wauly_CRP.Models;

public class FieldReportBuildInfo
{
    public int BuildId { get; set; }

    public int PlatformId { get; set; }

    public string PlatformName { get; set; } = string.Empty;

    public string Version { get; set; } = string.Empty;

    public string ReleaseType { get; set; } = string.Empty;

    public DateTime UploadedAt { get; set; }
}