using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Service.Identity;

public sealed class NicdEmployeeVerificationClient : IEmployeeVerificationClient
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly HttpClient _httpClient;
    private readonly UserVerificationOptions _options;
    private readonly ILogger<NicdEmployeeVerificationClient> _logger;

    public NicdEmployeeVerificationClient(
        HttpClient httpClient,
        IOptions<UserVerificationOptions> options,
        ILogger<NicdEmployeeVerificationClient> logger)
    {
        _httpClient = httpClient;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<EmployeeVerificationResult> VerifyAsync(
        string employeeNumber,
        DateOnly dateOfBirth,
        string surname,
        CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(_options.BaseUrl, UriKind.Absolute, out var baseUri))
        {
            return Failed("Employee verification is not configured.");
        }

        var requestUri = new Uri(new Uri(baseUri.ToString().TrimEnd('/') + "/"), _options.VerifyPath.TrimStart('/'));
        var body = new VerifyEmployeeRequest
        {
            HrNumber = employeeNumber.Trim(),
            Dob = dateOfBirth.ToString("yyyy-MM-dd"),
            Surname = surname.Trim()
        };

        try
        {
            using var response = await _httpClient.PostAsJsonAsync(requestUri, body, JsonOptions, cancellationToken);
            var rawBody = await response.Content.ReadAsStringAsync(cancellationToken);

            if (string.IsNullOrWhiteSpace(rawBody))
            {
                _logger.LogWarning("Employee verification returned an empty body with status {StatusCode}.", (int)response.StatusCode);
                return Failed("Employee verification did not return a result.");
            }

            var payload = JsonSerializer.Deserialize<VerifyEmployeeResponse>(rawBody, JsonOptions);
            if (payload is null)
            {
                _logger.LogWarning("Employee verification returned an invalid JSON body with status {StatusCode}.", (int)response.StatusCode);
                return Failed("Employee verification did not return a result.");
            }

            if (!response.IsSuccessStatusCode || !payload.Success || payload.Session is null)
            {
                _logger.LogInformation(
                    "Employee verification was declined for {EmployeeNumber} with status {StatusCode}.",
                    body.HrNumber,
                    (int)response.StatusCode);
                return Failed(string.IsNullOrWhiteSpace(payload.Error)
                    ? "Those details could not be verified."
                    : payload.Error);
            }

            var session = payload.Session;
            var hierarchy = (session.ReportingHierarchy.Count > 0 ? session.ReportingHierarchy : payload.ReportingHierarchy)
                .Select(h => new VerifiedReportingHierarchyItem
                {
                    Level = h.Level,
                    EmployeeRid = h.EmployeeRid,
                    HrNumber = h.HrNumber?.Trim(),
                    Title = h.Title?.Trim(),
                    FirstName = h.FirstName?.Trim(),
                    Surname = h.Surname?.Trim(),
                    FullName = h.FullName?.Trim(),
                    Email = h.Email?.Trim(),
                    Phone = h.Phone?.Trim(),
                    MobilePhone = h.MobilePhone?.Trim(),
                    Occupation = h.Occupation?.Trim(),
                    JobTitle = h.JobTitle?.Trim(),
                    Department = h.Department?.Trim(),
                    OccupationRid = h.OccupationRid is > 0 ? h.OccupationRid : null,
                    DepartmentRid = h.DepartmentRid is > 0 ? h.DepartmentRid : null,
                    SupervisorEmpNum = h.SupervisorEmpNum?.Trim(),
                    SupervisorName = h.SupervisorName?.Trim()
                })
                .ToList();

            return new EmployeeVerificationResult
            {
                IsVerified = true,
                EmployeeNumber = string.IsNullOrWhiteSpace(session.HrNumber) ? body.HrNumber : session.HrNumber.Trim(),
                FirstName = session.Profile?.FirstName?.Trim(),
                Surname = string.IsNullOrWhiteSpace(session.Surname) ? body.Surname : session.Surname.Trim(),
                Email = FirstNonEmpty(session.Email, session.Profile?.Email),
                Address = FirstNonEmpty(session.Profile?.Address, session.Address),
                Department = FirstNonEmpty(session.Profile?.Department, session.Department),
                DepartmentRid = session.Profile?.DepartmentRid ?? session.DepartmentRid,
                Occupation = FirstNonEmpty(session.Profile?.Occupation, session.Occupation),
                OccupationRid = session.Profile?.OccupationRid ?? session.OccupationRid,
                EmployeeRid = session.EmployeeRid > 0 && session.EmployeeRid <= int.MaxValue ? (int)session.EmployeeRid : null,
                ExternalSubjectId = session.UserUid?.ToString()
                    ?? (session.EmployeeRid > 0 ? session.EmployeeRid.ToString() : null),
                RawSessionJson = rawBody,
                ReportingHierarchy = hierarchy
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException)
        {
            _logger.LogError(ex, "Employee verification could not reach {RequestUri}.", requestUri);
            return Failed("Employee verification is unavailable. Try again later.");
        }
    }

    private static EmployeeVerificationResult Failed(string error) =>
        new() { IsVerified = false, Error = error };

    private static string? FirstNonEmpty(params string?[] values) =>
        values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value))?.Trim();

    private sealed class VerifyEmployeeRequest
    {
        public string HrNumber { get; set; } = "";

        public string Dob { get; set; } = "";

        public string Surname { get; set; } = "";
    }

    private sealed class VerifyEmployeeResponse
    {
        public bool Success { get; set; }

        public EmployeeSession? Session { get; set; }

        public List<HierarchyNode> ReportingHierarchy { get; set; } = [];

        public string? Error { get; set; }
    }

    private sealed class EmployeeSession
    {
        public string? HrNumber { get; set; }

        public string? Surname { get; set; }

        public string? Email { get; set; }

        public string? Address { get; set; }

        public string? Department { get; set; }

        public int? DepartmentRid { get; set; }

        public string? Occupation { get; set; }

        public int? OccupationRid { get; set; }

        public long EmployeeRid { get; set; }

        public long? UserUid { get; set; }

        public EmployeeProfile? Profile { get; set; }

        public List<HierarchyNode> ReportingHierarchy { get; set; } = [];
    }

    private sealed class EmployeeProfile
    {
        public string? FirstName { get; set; }

        public string? Email { get; set; }

        public string? Address { get; set; }

        public string? Department { get; set; }

        public int? DepartmentRid { get; set; }

        public string? Occupation { get; set; }

        public int? OccupationRid { get; set; }
    }

    private sealed class HierarchyNode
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
}