namespace Wauly_CRP.Models.Telemetry;

public sealed class CrashDeviceStateDto
{
    public string? OsVersion { get; set; }

    public bool? IsPlaying { get; set; }

    public string? CurrentPlaylistId { get; set; }

    public string? CurrentContentId { get; set; }
}