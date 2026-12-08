namespace Wauly_CRP.Models;

public class FieldReportAttachment
{
    public int Id { get; set; }

    public int FieldReportId { get; set; }

    public string FileName { get; set; } = string.Empty;

    public string FilePath { get; set; } = string.Empty;

    public DateTime UploadedAt { get; set; }
}