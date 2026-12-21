using System.ComponentModel.DataAnnotations;

namespace Web.Models;

public sealed class VerifyEmployeeForm
{
    [Required(ErrorMessage = "Employee number is required.")]
    [Display(Name = "Employee number")]
    public string EmployeeNumber { get; set; } = "";

    [Required(ErrorMessage = "Date of birth is required.")]
    [DataType(DataType.Date)]
    [Display(Name = "Date of birth")]
    public DateOnly? DateOfBirth { get; set; }

    [Required(ErrorMessage = "Surname is required.")]
    [Display(Name = "Surname")]
    public string Surname { get; set; } = "";

    // Complete employee information returned by the verification service.
    public int? EmployeeRid { get; set; }
    public DateOnly? EmploymentDate { get; set; }
    public string? FirstName { get; set; }
    public string? Email { get; set; }
    public string? Address { get; set; }
    public string? IdNumber { get; set; }
    public string? Cell { get; set; }
    public string? Telephone { get; set; }
    public string? Occupation { get; set; }
    public int? OccupationRid { get; set; }
    public string? Department { get; set; }
    public int? DepartmentRid { get; set; }
    public List<VerifiedReportingLevel> ReportingHierarchy { get; set; } = new();

    public string FullName => string.Join(" ", new[] { FirstName, Surname }
        .Where(s => !string.IsNullOrWhiteSpace(s))).Trim();

    public VerifiedReportingLevel? PrimaryManager => ReportingHierarchy
        .OrderBy(r => r.Level)
        .FirstOrDefault(r => r.Level == 1)
        ?? ReportingHierarchy.OrderBy(r => r.Level).FirstOrDefault();
}

public sealed class VerifiedEmployeePayload
{
    public bool Success { get; set; }
    public VerifiedEmployeeSessionData? Session { get; set; }
}

public sealed class VerifiedEmployeeSessionData
{
    public string? HrNumber { get; set; }
    public DateOnly? Dob { get; set; }
    public string? Surname { get; set; }
    public DateTime? VerifiedAt { get; set; }
    public int? EmployeeRid { get; set; }
    public string? Email { get; set; }
    public string? UserUid { get; set; }
    public string? UserType { get; set; }
    public bool HasWfhModuleAccess { get; set; }
    public VerifiedEmployeeProfileData? Profile { get; set; }
    public List<ReportingHierarchyData> ReportingHierarchy { get; set; } = new();
}

public sealed class VerifiedEmployeeProfileData
{
    public string? FirstName { get; set; }
    public string? Email { get; set; }
    public DateOnly? EmploymentDate { get; set; }
    public string? Address { get; set; }
    public string? IdNumber { get; set; }
    public string? Cell { get; set; }
    public string? Tel { get; set; }
    public string? Occupation { get; set; }
    public string? Department { get; set; }
    public int? OccupationRid { get; set; }
    public int? DepartmentRid { get; set; }
}

public sealed class VerifiedReportingLevel
{
    public int Level { get; set; }
    public int EmployeeRid { get; set; }
    public string? HrNumber { get; set; }
    public string? Title { get; set; }
    public string? FirstName { get; set; }
    public string? Surname { get; set; }
    public string? FullName { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? MobilePhone { get; set; }
    public string? Occupation { get; set; }
    public string? JobTitle { get; set; }
    public string? Department { get; set; }
    public int? OccupationRid { get; set; }
    public int? DepartmentRid { get; set; }
    public string? SupervisorEmpNum { get; set; }
    public string? SupervisorName { get; set; }
}

public sealed class ReportingHierarchyData
{
    public int Level { get; set; }
    public int EmployeeRid { get; set; }
    public string? HrNumber { get; set; }
    public string? Title { get; set; }
    public string? FirstName { get; set; }
    public string? Surname { get; set; }
    public string? FullName { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? MobilePhone { get; set; }
    public string? Occupation { get; set; }
    public string? JobTitle { get; set; }
    public string? Department { get; set; }
    public int? OccupationRid { get; set; }
    public int? DepartmentRid { get; set; }
    public string? SupervisorEmpNum { get; set; }
    public string? SupervisorName { get; set; }
}
