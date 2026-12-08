namespace Wauly_CRP.Models;

public class ApplicationUser
{
    public int Id { get; set; }

    public string FullName { get; set; } = string.Empty;

    public string Email { get; set; } = string.Empty;

    // Null until the user accepts the invitation
    public string? PasswordHash { get; set; }

    // TechTeam / OperationTeam
    public string Team { get; set; } = string.Empty;

    // References the existing roles table
    public int RoleId { get; set; }

    public string RoleName { get; set; } = string.Empty;

    public bool IsActive { get; set; } = false;

    // Pending / Accepted / Expired
    public string InvitationStatus { get; set; } = "Pending";

    // Store hashed invitation token, never the original token
    public string? InvitationTokenHash { get; set; }

    public DateTime? InvitationExpiresAt { get; set; }

    public DateTime? InvitationAcceptedAt { get; set; }

    public DateTime CreatedAt { get; set; }
}

