namespace Wauly_CRP.Models.Telemetry;

public sealed class CrashBreadcrumbDto
{
    public int Sequence { get; set; }

    public DateTimeOffset Timestamp { get; set; }

    public string Message { get; set; } = string.Empty;
}