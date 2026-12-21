namespace Data.Users;

public sealed class PortalUserRecord
{
    public int UserId { get; set; }

    public string? EmployeeNumber { get; set; }

    public string FullName { get; set; } = "";

    public string? Email { get; set; }
    public String? Address { get; set; }
    public string ?Department { get; set; }
    public string? Occupation { get; set; }
    public string? ExternalSubjectId { get; set; }
    public string? ManagerFullName { get; set; }

    public string? ManagerEmail { get; set; }

    public string? ManagerHrNumber { get; set; }

    public int? ManagerOccupationRid { get; set; }

    public int? ManagerDepartmentRid { get; set; }

    public string? ManagerJobTitle { get; set; }

    public int? ManagerEmployeeRid { get; set; }
    public string AuthProvider { get; set; } = "Verify";

    public bool IsActive { get; set; } = true;

    public DateTime CreatedAt { get; set; }

    public DateTime? LastLoginAt { get; set; }

    public IReadOnlyList<string> Roles { get; set; } = [];
}
