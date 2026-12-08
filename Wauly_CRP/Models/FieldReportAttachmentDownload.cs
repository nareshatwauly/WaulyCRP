namespace Wauly_CRP.Models;

public class FieldReportAttachmentDownload
{
    public int Id { get; set; }

    public int FieldReportId { get; set; }

    public string FileName { get; set; } = string.Empty;

    public string FilePath { get; set; } = string.Empty;
}