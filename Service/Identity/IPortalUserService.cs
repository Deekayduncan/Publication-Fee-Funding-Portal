namespace Service.Identity;

public interface IPortalUserService
{
    Task<PortalSignInResult> SignInWithEmployeeVerificationAsync(
        string employeeNumber,
        DateOnly dateOfBirth,
        string surname,
        CancellationToken cancellationToken);

    Task<PortalSignInResult> SignInWithEntraAsync(
        string externalSubjectId,
        string? fullName,
        string? email,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<PortalUserSummary>> ListUsersAsync(CancellationToken cancellationToken);
}

public sealed class PortalUserSummary
{
    public string FullName { get; init; } = "";

    public string? EmployeeNumber { get; init; }

    public string? Email { get; init; }

    public string AuthProvider { get; init; } = "";

    public bool IsActive { get; init; }

    public DateTime? LastLoginAt { get; init; }

    public IReadOnlyList<string> Roles { get; init; } = [];
}

public sealed class PortalSignInResult
{
    public bool Succeeded { get; init; }

    public string? Error { get; init; }

    public int UserId { get; init; }

    public string FullName { get; init; } = "";

    public string? Email { get; init; }

    public string? EmployeeNumber { get; init; }

    public string AuthProvider { get; init; } = "";

    public IReadOnlyList<string> Roles { get; init; } = [];

    public static PortalSignInResult Failed(string error) => new() { Succeeded = false, Error = error };
}
