using Data.Users;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Service.Identity;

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

        try
        {
            var existing = await _users.FindByEmployeeNumberAsync(verified.EmployeeNumber, cancellationToken);
            var saved = await _users.SaveAsync(new PortalUserRecord
            {
                UserId = existing?.UserId ?? 0,
                EmployeeNumber = verified.EmployeeNumber,
                FullName = BuildFullName(verified.FirstName, verified.Surname, verified.EmployeeNumber),
                Email = verified.Email ?? existing?.Email,
                ExternalSubjectId = verified.ExternalSubjectId ?? existing?.ExternalSubjectId,
                AuthProvider = existing?.AuthProvider ?? VerifyProvider,
                IsActive = true,
                CreatedAt = existing?.CreatedAt ?? DateTime.UtcNow,
                LastLoginAt = DateTime.UtcNow
            }, cancellationToken);

            await _users.EnsureRoleAsync(saved.UserId, ApplicantRole, cancellationToken);
            var roles = await _users.GetRoleCodesAsync(saved.UserId, cancellationToken);
            return Success(saved, roles);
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

    private static PortalSignInResult Success(PortalUserRecord user, IReadOnlyList<string> roles) =>
        new()
        {
            Succeeded = true,
            UserId = user.UserId,
            FullName = user.FullName,
            Email = user.Email,
            EmployeeNumber = user.EmployeeNumber,
            AuthProvider = user.AuthProvider,
            Roles = roles
        };

    private static string BuildFullName(string? firstName, string? surname, string employeeNumber)
    {
        var fullName = string.Join(' ', new[] { firstName, surname }.Where(part => !string.IsNullOrWhiteSpace(part)));
        return string.IsNullOrWhiteSpace(fullName) ? employeeNumber : fullName;
    }

    private static string? FirstNonEmpty(params string?[] values) =>
        values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value))?.Trim();
}
