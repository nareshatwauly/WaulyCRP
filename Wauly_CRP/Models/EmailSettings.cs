namespace Wauly_CRP.Models
{
    public class EmailSettings
    {
        public string SmtpHost { get; set; } = "";
        public int SmtpPort { get; set; } = 587;
        public string SmtpUsername { get; set; } = "";
        public string SmtpPassword { get; set; } = "";
        public string SenderEmail { get; set; } = "";
        public string SenderName { get; set; } = "Wauly CRP";
        public string ApplicationUrl { get; set; } = "";
    }
}
