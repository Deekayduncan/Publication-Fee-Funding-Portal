using System.Security.Claims;
using Service.Identity;

namespace Web.Security;

public static class PortalClaims
{
    public static List<Claim> Create(PortalSignInResult result)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, result.UserId.ToString()),
            new(ClaimTypes.Name, result.FullName),
            new("auth_provider", result.AuthProvider)
        };

        if (!string.IsNullOrWhiteSpace(result.Email))
        {
            claims.Add(new Claim(ClaimTypes.Email, result.Email));
        }

        if (!string.IsNullOrWhiteSpace(result.EmployeeNumber))
        {
            claims.Add(new Claim("employee_number", result.EmployeeNumber));
        }

        foreach (var role in result.Roles)
        {
            claims.Add(new Claim(ClaimTypes.Role, role));
        }

        return claims;
    }
}
