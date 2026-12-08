using System.ComponentModel.DataAnnotations;

namespace Wauly_CRP.Models
{
    public class RoleDetails
    {
        public int RoleId { get; set; }

        [Required(ErrorMessage = "Role Name is required")]
        public string RoleName { get; set; } = string.Empty;

        public string? Description { get; set; }

        public bool IsActive { get; set; } = true;

        public DateTime CreatedDate { get; set; }
    }
}
