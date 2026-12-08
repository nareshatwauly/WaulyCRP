namespace Wauly_CRP.Models;

public class FieldReportDetails
{
    public FieldReport Report { get; set; } = new();

    public List<FieldReportAttachment> Attachments { get; set; } = new();
}