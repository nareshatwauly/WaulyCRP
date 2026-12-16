
using Wauly_CRP.Models.Telemetry;

namespace Wauly_CRP.Services.Telemetry;

public static class CrashReportValidator
{
    public static Dictionary<string, string[]> Validate(
        CrashReportRequest request)
    {
        var errors = new Dictionary<string, string[]>();

        if (request.CrashId == Guid.Empty)
            errors["crashId"] = ["A valid crashId is required."];

        if (string.IsNullOrWhiteSpace(request.DeviceId))
            errors["deviceId"] = ["DeviceId is required."];
        else if (request.DeviceId.Length > 100)
            errors["deviceId"] = ["DeviceId cannot exceed 100 characters."];

        if (string.IsNullOrWhiteSpace(request.AppVersion))
            errors["appVersion"] = ["AppVersion is required."];
        else if (request.AppVersion.Length > 50)
            errors["appVersion"] = ["AppVersion cannot exceed 50 characters."];

        if (string.IsNullOrWhiteSpace(request.Platform))
            errors["platform"] = ["Platform is required."];
        else if (request.Platform.Length > 50)
            errors["platform"] = ["Platform cannot exceed 50 characters."];

        if (request.OccurredAt == default)
            errors["occurredAt"] = ["OccurredAt is required."];
        else if (request.OccurredAt > DateTimeOffset.UtcNow.AddMinutes(5))
            errors["occurredAt"] =
                ["OccurredAt cannot be more than 5 minutes in the future."];

        if (request.Exception is null ||
            string.IsNullOrWhiteSpace(request.Exception.Type))
        {
            errors["exception.type"] = ["Exception type is required."];
        }

        return errors;
    }
}
