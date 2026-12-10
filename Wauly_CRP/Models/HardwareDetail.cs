using System.ComponentModel.DataAnnotations;

namespace Wauly_CRP.Models;

public class HardwareDetail
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Hardware Model is required")]
    [StringLength(150)]
    public string HardwareModel { get; set; } = string.Empty;

    [Required(ErrorMessage = "Display Hardware Identifier is required")]
    [StringLength(150)]
    public string DisplayHardwareIdentifier { get; set; } = string.Empty;

    public int? PlatformId { get; set; }

    public string? PlatformName { get; set; }

    [StringLength(150)]
    public string? Manufacturer { get; set; }

    public string? Specifications { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime? UpdatedAt { get; set; }
}