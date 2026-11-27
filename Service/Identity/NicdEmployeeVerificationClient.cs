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
            var payload = await response.Content.ReadFromJsonAsync<VerifyEmployeeResponse>(JsonOptions, cancellationToken);

            if (payload is null)
            {
                _logger.LogWarning("Employee verification returned an empty body with status {StatusCode}.", (int)response.StatusCode);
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
            return new EmployeeVerificationResult
            {
                IsVerified = true,
                EmployeeNumber = string.IsNullOrWhiteSpace(session.HrNumber) ? body.HrNumber : session.HrNumber.Trim(),
                FirstName = session.Profile?.FirstName?.Trim(),
                Surname = string.IsNullOrWhiteSpace(session.Surname) ? body.Surname : session.Surname.Trim(),
                Email = FirstNonEmpty(session.Email, session.Profile?.Email),
                ExternalSubjectId = session.UserUid?.ToString()
                    ?? (session.EmployeeRid > 0 ? session.EmployeeRid.ToString() : null)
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

        public string? Error { get; set; }
    }

    private sealed class EmployeeSession
    {
        public string? HrNumber { get; set; }

        public string? Surname { get; set; }

        public string? Email { get; set; }

        public long EmployeeRid { get; set; }

        public long? UserUid { get; set; }

        public EmployeeProfile? Profile { get; set; }
    }

    private sealed class EmployeeProfile
    {
        public string? FirstName { get; set; }

        public string? Email { get; set; }
    }
}
