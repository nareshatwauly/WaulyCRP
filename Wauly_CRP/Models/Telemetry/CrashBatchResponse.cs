namespace Wauly_CRP.Models.Telemetry;

public sealed class CrashBatchResponse
{
    public Guid BatchId { get; set; }

    public bool Replay { get; set; }

    public int Accepted { get; set; }

    public int Duplicates { get; set; }

    public int Rejected { get; set; }

    public List<CrashBatchItemResult> Results { get; set; } = [];
}

public sealed class CrashBatchItemResult
{
    public Guid? CrashId { get; set; }

    public int ItemIndex { get; set; }

    public string Status { get; set; } = string.Empty;

    public string? Message { get; set; }

    public Dictionary<string, string[]>? Errors { get; set; }
}