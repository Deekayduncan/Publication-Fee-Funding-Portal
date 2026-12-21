using Data.Users;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Service.Identity;

public sealed class PortalUserViewModel
{
    public int UserId { get; init; }
    public string? EmployeeNumber { get; init; }
    public string FullName { get; init; } = string.Empty;
    public string? Email { get; init; }
    public string? Address { get; init; }
    public string? Department { get; init; }
    public string? Occupation { get; init; }
    public string? ManagerFullName { get; init; }
    public string? ManagerEmail { get; init; }
    public string? ManagerHrNumber { get; init; }
    public int? ManagerOccupationRid { get; init; }
    public int? ManagerDepartmentRid { get; init; }
    public string? ManagerJobTitle { get; init; }
    public int? ManagerEmployeeRid { get; init; }
    public string AuthProvider { get; init; } = string.Empty;
    public bool IsActive { get; init; }

    public DateTime CreatedAt { get; init; }
    public DateTime? LastLoginAt { get; init; }
    public IReadOnlyList<string> Roles { get; init; } = [];

}

public sealed class PortalUserService : IPortalUserService
{
    public const string VerifyProvider = "Verify";
    public const string EntraProvider = "Entra";
    public const string ApplicantRole = "Applicant";
    public const string SystemAdministratorRole = "SystemAdministrator";

    private readonly IEmployeeVerificationClient _verification;
    private readonly IPortalUserRepository _users;
    private readonly AzureAdOptions _azureAd;
    private readonly ILogger<PortalUserService> _logger;

    public PortalUserService(
        IEmployeeVerificationClient verification,
        IPortalUserRepository users,
        IOptions<AzureAdOptions> azureAd,
        ILogger<PortalUserService> logger)
    {
        _verification = verification;
        _users = users;
        _azureAd = azureAd.Value;
        _logger = logger;
    }

    public async Task<PortalSignInResult> SignInWithEmployeeVerificationAsync(
        string employeeNumber,
        DateOnly dateOfBirth,
        string surname,
        CancellationToken cancellationToken)
    {
        var verified = await _verification.VerifyAsync(employeeNumber, dateOfBirth, surname, cancellationToken);
        if (!verified.IsVerified || string.IsNullOrWhiteSpace(verified.EmployeeNumber))
        {
            return PortalSignInResult.Failed(verified.Error ?? "Those details could not be verified.");
        }

        var primaryManager = verified.ReportingHierarchy
            .OrderBy(h => h.Level)
            .FirstOrDefault(h => h.Level == 1)
            ?? verified.ReportingHierarchy.OrderBy(h => h.Level).FirstOrDefault();

        var managerFullName = primaryManager is null
            ? null
            : (!string.IsNullOrWhiteSpace(primaryManager.FullName)
                ? primaryManager.FullName.Trim()
                : NullIfWhiteSpace(string.Join(" ", new[] { primaryManager.FirstName, primaryManager.Surname }.Where(s => !string.IsNullOrWhiteSpace(s))).Trim()));

        var managerJobTitle = primaryManager is null
            ? null
            : FirstNonEmpty(primaryManager.JobTitle, primaryManager.Occupation);

        try
        {
            var existing = await _users.FindByEmployeeNumberAsync(verified.EmployeeNumber, cancellationToken);
            var saved = await _users.SaveAsync(new PortalUserRecord
            {
                UserId = existing?.UserId ?? 0,
                EmployeeNumber = verified.EmployeeNumber,
                FullName = BuildFullName(verified.FirstName, verified.Surname, verified.EmployeeNumber),
                Email = verified.Email ?? existing?.Email,
                Address = verified.Address ?? existing?.Address,
                Department = verified.Department ?? existing?.Department,
                Occupation = verified.Occupation ?? existing?.Occupation,
                ManagerFullName = managerFullName ?? existing?.ManagerFullName,
                ManagerEmail = NullIfWhiteSpace(primaryManager?.Email) ?? existing?.ManagerEmail,
                ManagerHrNumber = NullIfWhiteSpace(primaryManager?.HrNumber) ?? existing?.ManagerHrNumber,
                ManagerOccupationRid = primaryManager?.OccupationRid is > 0 ? primaryManager.OccupationRid : existing?.ManagerOccupationRid,
                ManagerDepartmentRid = primaryManager?.DepartmentRid is > 0 ? primaryManager.DepartmentRid : existing?.ManagerDepartmentRid,
                ManagerJobTitle = managerJobTitle ?? existing?.ManagerJobTitle,
                ManagerEmployeeRid = primaryManager?.EmployeeRid > 0 ? primaryManager.EmployeeRid : existing?.ManagerEmployeeRid,
                ExternalSubjectId = verified.ExternalSubjectId ?? existing?.ExternalSubjectId,
                AuthProvider = existing?.AuthProvider ?? VerifyProvider,
                IsActive = true,
                CreatedAt = existing?.CreatedAt ?? DateTime.UtcNow,
                LastLoginAt = DateTime.UtcNow
            }, cancellationToken);

            var roles = await _users.GetRoleCodesAsync(saved.UserId, cancellationToken);
            if (roles.Count == 0)
            {
                await _users.EnsureRoleAsync(saved.UserId, ApplicantRole, cancellationToken);
                roles = await _users.GetRoleCodesAsync(saved.UserId, cancellationToken);
            }

            return Success(saved, roles, verified.RawSessionJson, verified.ReportingHierarchy);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Could not store the portal user for employee {EmployeeNumber}.", verified.EmployeeNumber);
            return PortalSignInResult.Failed("The portal could not save your user record. Try again later.");
        }
    }

    public async Task<PortalSignInResult> SignInWithEntraAsync(
        string externalSubjectId,
        string? fullName,
        string? email,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(externalSubjectId))
        {
            return PortalSignInResult.Failed("Microsoft 365 did not return an account id.");
        }

        try
        {
            var existing = await _users.FindByExternalSubjectAsync(EntraProvider, externalSubjectId, cancellationToken);
            var saved = await _users.SaveAsync(new PortalUserRecord
            {
                UserId = existing?.UserId ?? 0,
                EmployeeNumber = existing?.EmployeeNumber,
                FullName = FirstNonEmpty(fullName, existing?.FullName, email) ?? "Administrator",
                Email = email ?? existing?.Email,
                ManagerFullName = existing?.ManagerFullName,
                ManagerEmail = existing?.ManagerEmail,
                ManagerHrNumber = existing?.ManagerHrNumber,
                ManagerOccupationRid = existing?.ManagerOccupationRid,
                ManagerDepartmentRid = existing?.ManagerDepartmentRid,
                ManagerJobTitle = existing?.ManagerJobTitle,
                ManagerEmployeeRid = existing?.ManagerEmployeeRid,
                ExternalSubjectId = externalSubjectId,
                AuthProvider = EntraProvider,
                IsActive = true,
                CreatedAt = existing?.CreatedAt ?? DateTime.UtcNow,
                LastLoginAt = DateTime.UtcNow
            }, cancellationToken);

            if (IsBootstrapAdmin(email))
            {
                await _users.EnsureRoleAsync(saved.UserId, SystemAdministratorRole, cancellationToken);
            }

            var roles = await _users.GetRoleCodesAsync(saved.UserId, cancellationToken);
            return Success(saved, roles);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Could not store the portal user for Microsoft 365 subject {SubjectId}.", externalSubjectId);
            return PortalSignInResult.Failed("The portal could not save your administrator record.");
        }
    }

    public async Task<PortalUserViewModel?> GetUserViewAsync(
        string employeeNumber,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(employeeNumber))
        {
            return null;
        }

        var normalizedEmployeeNumber = employeeNumber.Trim();
        var user = await _users.FindByEmployeeNumberAsync(normalizedEmployeeNumber, cancellationToken);
        if (user is null)
        {
            return null;
        }

        var roles = await _users.GetRoleCodesAsync(user.UserId, cancellationToken);

        return new PortalUserViewModel
        {
            UserId = user.UserId,
            EmployeeNumber = user.EmployeeNumber,
            FullName = user.FullName,
            Email = user.Email,
            Address = user.Address,
            Department = user.Department,
            Occupation = user.Occupation,
            ManagerFullName = user.ManagerFullName,
            ManagerEmail = user.ManagerEmail,
            ManagerHrNumber = user.ManagerHrNumber,
            ManagerOccupationRid = user.ManagerOccupationRid,
            ManagerDepartmentRid = user.ManagerDepartmentRid,
            ManagerJobTitle = user.ManagerJobTitle,
            ManagerEmployeeRid = user.ManagerEmployeeRid,
            AuthProvider = user.AuthProvider,
            IsActive = user.IsActive,
            CreatedAt = user.CreatedAt,
            LastLoginAt = user.LastLoginAt,
            Roles = roles
        };
    }

    public async Task<IReadOnlyList<PortalUserSummary>> ListUsersAsync(CancellationToken cancellationToken)
    {
        var users = await _users.ListAsync(cancellationToken);
        return users.Select(user => new PortalUserSummary
        {
            FullName = user.FullName,
            EmployeeNumber = user.EmployeeNumber,
            Email = user.Email,
            AuthProvider = user.AuthProvider,
            IsActive = user.IsActive,
            LastLoginAt = user.LastLoginAt,
            Roles = user.Roles
        }).ToList();
    }

    private bool IsBootstrapAdmin(string? email)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(_azureAd.AdminUpns))
        {
            return false;
        }

        return _azureAd.AdminUpns
            .Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(upn => string.Equals(upn, email, StringComparison.OrdinalIgnoreCase));
    }

    private static PortalSignInResult Success(
        PortalUserRecord user,
        IReadOnlyList<string> roles,
        string? rawSessionJson = null,
        IReadOnlyList<VerifiedReportingHierarchyItem>? reportingHierarchy = null) =>
        new()
        {
            Succeeded = true,
            UserId = user.UserId,
            FullName = user.FullName,
            Email = user.Email,
            EmployeeNumber = user.EmployeeNumber,
            Address = user.Address,
            Department = user.Department,
            Occupation = user.Occupation,
            ManagerFullName = user.ManagerFullName,
            ManagerEmail = user.ManagerEmail,
            ManagerHrNumber = user.ManagerHrNumber,
            ManagerOccupationRid = user.ManagerOccupationRid,
            ManagerDepartmentRid = user.ManagerDepartmentRid,
            ManagerJobTitle = user.ManagerJobTitle,
            ManagerEmployeeRid = user.ManagerEmployeeRid,
            RawSessionJson = rawSessionJson,
            ReportingHierarchy = reportingHierarchy ?? [],
            AuthProvider = user.AuthProvider,
            Roles = roles
        };

    private static string BuildFullName(string? firstName, string? surname, string employeeNumber)
    {
        var fullName = string.Join(' ', new[] { firstName, surname }.Where(part => !string.IsNullOrWhiteSpace(part)));
        return string.IsNullOrWhiteSpace(fullName) ? employeeNumber : fullName;
    }

    private static string? NullIfWhiteSpace(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string? FirstNonEmpty(params string?[] values) =>
        values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value))?.Trim();
}