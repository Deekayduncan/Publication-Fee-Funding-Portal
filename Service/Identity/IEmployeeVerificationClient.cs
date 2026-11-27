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

    public string? ExternalSubjectId { get; init; }
}
