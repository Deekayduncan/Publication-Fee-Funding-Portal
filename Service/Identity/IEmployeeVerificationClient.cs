namespace Service.Identity;

/// <summary>
/// Calls the existing NICD employee check. This portal does not offer registration.
/// </summary>
public interface IEmployeeVerificationClient
{
    Task<EmployeeVerificationResult> VerifyAsync(
        string employeeNumber,
        DateOnly dateOfBirth,
        string surname,
        CancellationToken cancellationToken);
}

public sealed class EmployeeVerificationResult
{
    public bool IsVerified { get; init; }

    public string? Error { get; init; }

    public string? EmployeeNumber { get; init; }

    public string? FirstName { get; init; }

    public string? Surname { get; init; }

    public string? Email { get; init; }

    public string? Address { get; init; }

    public string? Department { get; init; }

    public int? DepartmentRid { get; init; }

    public string? Occupation { get; init; }

    public int? OccupationRid { get; init; }

    public int? EmployeeRid { get; init; }

    public string? ExternalSubjectId { get; init; }

    public string? RawSessionJson { get; init; }

    public IReadOnlyList<VerifiedReportingHierarchyItem> ReportingHierarchy { get; init; } = [];
}

public sealed class VerifiedReportingHierarchyItem
{
    public int Level { get; init; }

    public int EmployeeRid { get; init; }

    public string? HrNumber { get; init; }

    public string? Title { get; init; }

    public string? FirstName { get; init; }

    public string? Surname { get; init; }

    public string? FullName { get; init; }

    public string? Email { get; init; }

    public string? Phone { get; init; }

    public string? MobilePhone { get; init; }

    public string? Occupation { get; init; }

    public string? JobTitle { get; init; }

    public string? Department { get; init; }

    public int? OccupationRid { get; init; }

    public int? DepartmentRid { get; init; }

    public string? SupervisorEmpNum { get; init; }

    public string? SupervisorName { get; init; }
}