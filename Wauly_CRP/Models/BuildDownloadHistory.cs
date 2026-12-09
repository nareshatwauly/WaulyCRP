namespace Wauly_CRP.Models;

public class BuildDownloadHistory
{
    public long Id { get; set; }
    public int? UserId { get; set; }
    public string DownloadedBy { get; set; } = string.Empty;
    public string? UserRole { get; set; }
    public string? Team { get; set; }
    public int? BuildId { get; set; }
    public string BuildVersion { get; set; } = string.Empty;
    public int? PlatformId { get; set; }
    public string PlatformName { get; set; } = string.Empty;
    public DateTime DownloadedAt { get; set; } = DateTime.UtcNow;
}