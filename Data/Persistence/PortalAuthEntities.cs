namespace Data.Persistence;

public sealed class PortalUserEntity
{
    public int UserId { get; set; }

    public string? EmployeeNumber { get; set; }

    public string FullName { get; set; } = "";

    public string? Email { get; set; }

    public string? ExternalSubjectId { get; set; }

    public string AuthProvider { get; set; } = "Verify";

    public bool IsActive { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? LastLoginAt { get; set; }
}

public sealed class RoleEntity
{
    public int RoleId { get; set; }

    public string Code { get; set; } = "";

    public bool IsActive { get; set; }
}

public sealed class UserRoleEntity
{
    public int UserRoleId { get; set; }

    public int UserId { get; set; }

    public int RoleId { get; set; }

    public DateTime AssignedAt { get; set; }

    public int? AssignedByUserId { get; set; }

    public DateTime? ExpiresAt { get; set; }

    public bool IsActive { get; set; }
}
