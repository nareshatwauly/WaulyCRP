namespace Wauly_CRP.Models.Telemetry;

public sealed class CrashBatchRequest
{
    public Guid BatchId { get; set; }

    public string DeviceId { get; set; } = string.Empty;

    public List<CrashBatchItemRequest?> Crashes { get; set; } = [];
}