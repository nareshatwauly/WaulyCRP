namespace Wauly_CRP.Models
{
    public class FieldReportResponse
    {
        public int Id { get; set; }
        public int FieldReportId { get; set; }
        public string Status { get; set; } = "Open";
        public string Comments { get; set; } = string.Empty;
        public string RespondedBy { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }

        public List<FieldReportResponseAttachment> Attachments
        { get; set; } = new();
    }

    public class FieldReportResponseAttachment
    {
        public int Id { get; set; }
        public int ResponseId { get; set; }
        public string FileName { get; set; } = string.Empty;
        public string FilePath { get; set; } = string.Empty;
        public string? ContentType { get; set; }
        public DateTime UploadedAt { get; set; }
    }

    public class FieldReportResponseInput
    {
        public int FieldReportId { get; set; }
        public string Status { get; set; } = "In Progress";
        public string Comments { get; set; } = string.Empty;
    }
}
