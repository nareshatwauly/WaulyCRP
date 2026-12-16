namespace Wauly_CRP.Models.Telemetry;

public sealed class CrashReportRequest
{
    public Guid CrashId { get; set; }

    public string DeviceId { get; set; } = string.Empty;

    public int? ReleaseId { get; set; }

    public string AppVersion { get; set; } = string.Empty;

    public string Platform { get; set; } = string.Empty;

    public DateTimeOffset OccurredAt { get; set; }

    public CrashExceptionDto? Exception { get; set; }

    public CrashDeviceStateDto? DeviceState { get; set; }

    public List<CrashBreadcrumbDto>? Breadcrumbs { get; set; }
}