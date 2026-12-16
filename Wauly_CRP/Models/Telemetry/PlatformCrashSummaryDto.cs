namespace Wauly_CRP.Models.Telemetry;

public sealed class PlatformCrashSummaryDto
{
    public string Platform { get; set; } = string.Empty;
    public long TotalCrashes { get; set; }
}