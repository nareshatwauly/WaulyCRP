namespace Wauly_CRP.Models.Telemetry;

public sealed class CrashExceptionDto
{
    public string Type { get; set; } = string.Empty;

    public string? Message { get; set; }

    public string? StackTrace { get; set; }
}