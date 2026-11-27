namespace Data.Users;

public sealed class PortalUserRecord
{
    public int UserId { get; set; }

    public string? EmployeeNumber { get; set; }

    public string FullName { get; set; } = "";

    public string? Email { get; set; }

    public string? ExternalSubjectId { get; set; }

    public string AuthProvider { get; set; } = "Verify";

    public bool IsActive { get; set; } = true;

    public DateTime CreatedAt { get; set; }

    public DateTime? LastLoginAt { get; set; }

    public IReadOnlyList<string> Roles { get; set; } = [];
}
