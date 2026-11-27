namespace Service.Identity;

/// <summary>
/// Checks an employee against the existing NHLS verification API.
/// This portal does not register accounts.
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

    public string? FullName { get; init; }

    public string? Email { get; init; }
}
