namespace Wauly_CRP.Models;

public class Platform
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string FileExtension { get; set; } = string.Empty;

    public bool IsActive { get; set; }
}