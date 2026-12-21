using System.Collections;
using System.Linq;
using System.Reflection;
using System.Security.Claims;
using System.Text.Json;
using Data.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Service.Identity;
using Web.Models;
using Web.Security;

namespace Web.Controllers;

public class AccountController : Controller
{
    private readonly IPortalUserService _users;
    private readonly ApcDbContext _db;
    private readonly AzureAdOptions _azureAd;

    public AccountController(
        IPortalUserService users,
        ApcDbContext db,
        IOptions<AzureAdOptions> azureAd)
    {
        _users = users;
        _db = db;
        _azureAd = azureAd.Value;
    }

    [HttpGet]
    public IActionResult Index() => View("Verify");

    [HttpGet]
    public IActionResult Verify() => View(new VerifyEmployeeForm());

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> VerifyEmployee(VerifyEmployeeForm form, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid || form.DateOfBirth is null)
        {
            ViewData["VerifyError"] = "Enter your employee number, date of birth, and surname.";
            return View("Verify", form);
        }

        var result = await _users.SignInWithEmployeeVerificationAsync(
            form.EmployeeNumber,
            form.DateOfBirth.Value,
            form.Surname,
            cancellationToken);

        if (!result.Succeeded)
        {
            ViewData["VerifyError"] = result.Error;
            return View("Verify", form);
        }

        PopulateVerifiedForm(form, result);
        StoreVerifiedEmployeeSession(form, result);
        await SaveManagerDetailsToAppUserAsync(form, result, cancellationToken);
        await SignInPortalUserAsync(result);

        var isApplicant = result.Roles.Count == 0 ||
                          result.Roles.Any(r => string.Equals(r, PortalUserService.ApplicantRole, StringComparison.OrdinalIgnoreCase));

        return isApplicant
            ? RedirectToAction("Index", "Home")
            : RedirectToAction("Inbox", "Home");
    }

    [Authorize]
    [HttpGet]
    public async Task<IActionResult> UserProfile(string? employeeNumber, CancellationToken cancellationToken)
    {
        var empNo = ResolveEmployeeNumber(employeeNumber);
        if (string.IsNullOrWhiteSpace(empNo))
        {
            return BadRequest("Employee number could not be resolved.");
        }

        var profile = await _users.GetUserViewAsync(empNo, cancellationToken);
        if (profile is null)
        {
            return NotFound();
        }

        return View(profile);
    }

    [Authorize]
    [HttpGet]
    public async Task<IActionResult> GetUserProfile(string? employeeNumber, CancellationToken cancellationToken)
    {
        var empNo = ResolveEmployeeNumber(employeeNumber);
        if (string.IsNullOrWhiteSpace(empNo))
        {
            return BadRequest(new { message = "Employee number could not be resolved." });
        }

        var profile = await _users.GetUserViewAsync(empNo, cancellationToken);
        if (profile is null)
        {
            return NotFound(new { message = "User profile not found." });
        }

        return Ok(profile);
    }

    [HttpGet]
    public IActionResult AdminLogin()
    {
        ViewData["EntraReady"] = _azureAd.IsConfigured;
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult AdminLoginConfirmed()
    {
        if (!_azureAd.IsConfigured)
        {
            ViewData["EntraReady"] = false;
            return View("AdminLogin");
        }

        return Challenge(
            new AuthenticationProperties { RedirectUri = Url.Action("Index", "Home") },
            OpenIdConnectDefaults.AuthenticationScheme);
    }

    [Authorize(Roles = "SystemAdministrator,AarAdministrator")]
    [HttpGet]
    public async Task<IActionResult> Users(CancellationToken cancellationToken)
    {
        var users = await _users.ListUsersAsync(cancellationToken);
        return View(users);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        HttpContext.Session?.Clear();
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToAction(nameof(Index));
    }

    private string? ResolveEmployeeNumber(string? employeeNumber) =>
        employeeNumber?.Trim()
        ?? HttpContext.Session?.GetString("VerifiedEmployeeNumber")
        ?? HttpContext.Session?.GetString("EmployeeNumber")
        ?? User.FindFirst("EmployeeNumber")?.Value;

    private Task SignInPortalUserAsync(PortalSignInResult result)
    {
        var identity = new ClaimsIdentity(PortalClaims.Create(result), CookieAuthenticationDefaults.AuthenticationScheme);
        return HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(identity));
    }

    private static void PopulateVerifiedForm(
        VerifyEmployeeForm form,
        PortalSignInResult result)
    {
        var data = ExtractVerifiedData(result, form);

        form.EmployeeNumber = data.HrNumber ?? form.EmployeeNumber;
        form.Surname = data.Surname ?? form.Surname;

        form.EmployeeRid = data.EmployeeRid;
        form.DateOfBirth = data.Dob ?? form.DateOfBirth;

        form.FirstName = data.FirstName;
        form.Email = data.Email;

        form.Address = data.Address;
        form.IdNumber = data.IdNumber;
        form.Cell = data.Cell;
        form.Telephone = data.Telephone;

        form.EmploymentDate = data.EmploymentDate;

        form.Department = data.Department;
        form.DepartmentRid = data.DepartmentRid;

        form.Occupation = data.Occupation;
        form.OccupationRid = data.OccupationRid;

        form.ReportingHierarchy = data.ReportingHierarchy;
    }

    private async Task SaveManagerDetailsToAppUserAsync(
        VerifyEmployeeForm form,
        PortalSignInResult result,
        CancellationToken cancellationToken)
    {
        var data = ExtractVerifiedData(result, form);
        var manager = data.ReportingHierarchy
            .OrderBy(h => h.Level)
            .FirstOrDefault(h => h.Level == 1)
            ?? data.ReportingHierarchy.OrderBy(h => h.Level).FirstOrDefault();

        if (manager is null)
        {
            return;
        }

        var managerFullName = !string.IsNullOrWhiteSpace(manager.FullName)
            ? manager.FullName.Trim()
            : string.Join(" ", new[] { manager.FirstName, manager.Surname }.Where(s => !string.IsNullOrWhiteSpace(s))).Trim();

        var managerJobTitle = !string.IsNullOrWhiteSpace(manager.JobTitle)
            ? manager.JobTitle.Trim()
            : manager.Occupation?.Trim();

        var empNo = (data.HrNumber ?? result.EmployeeNumber ?? form.EmployeeNumber)?.Trim();

        try
        {
            if (result.UserId > 0)
            {
                await _db.Database.ExecuteSqlRawAsync(
                    @"UPDATE [apc].[AppUser]
                      SET [ManagerFullName] = {1},
                          [ManagerEmail] = {2},
                          [ManagerHrNumber] = {3},
                          [ManagerOccupationRid] = {4},
                          [ManagerDepartmentRid] = {5},
                          [ManagerJobTitle] = {6},
                          [ManagerEmployeeRid] = {7}
                      WHERE [UserId] = {0}",
                    [
                        result.UserId,
                        string.IsNullOrWhiteSpace(managerFullName) ? null : managerFullName,
                        string.IsNullOrWhiteSpace(manager.Email) ? null : manager.Email.Trim(),
                        string.IsNullOrWhiteSpace(manager.HrNumber) ? null : manager.HrNumber.Trim(),
                        manager.OccupationRid is > 0 ? manager.OccupationRid : null,
                        manager.DepartmentRid is > 0 ? manager.DepartmentRid : null,
                        string.IsNullOrWhiteSpace(managerJobTitle) ? null : managerJobTitle,
                        manager.EmployeeRid > 0 ? manager.EmployeeRid : null
                    ],
                    cancellationToken);
            }
            else if (!string.IsNullOrWhiteSpace(empNo))
            {
                await _db.Database.ExecuteSqlRawAsync(
                    @"UPDATE [apc].[AppUser]
                      SET [ManagerFullName] = {1},
                          [ManagerEmail] = {2},
                          [ManagerHrNumber] = {3},
                          [ManagerOccupationRid] = {4},
                          [ManagerDepartmentRid] = {5},
                          [ManagerJobTitle] = {6},
                          [ManagerEmployeeRid] = {7}
                      WHERE [EmployeeNumber] = {0}",
                    [
                        empNo,
                        string.IsNullOrWhiteSpace(managerFullName) ? null : managerFullName,
                        string.IsNullOrWhiteSpace(manager.Email) ? null : manager.Email.Trim(),
                        string.IsNullOrWhiteSpace(manager.HrNumber) ? null : manager.HrNumber.Trim(),
                        manager.OccupationRid is > 0 ? manager.OccupationRid : null,
                        manager.DepartmentRid is > 0 ? manager.DepartmentRid : null,
                        string.IsNullOrWhiteSpace(managerJobTitle) ? null : managerJobTitle,
                        manager.EmployeeRid > 0 ? manager.EmployeeRid : null
                    ],
                    cancellationToken);
            }
        }
        catch
        {
            // Ignore if columns are not yet added to [apc].[AppUser]
        }
    }

    private void StoreVerifiedEmployeeSession(VerifyEmployeeForm form, PortalSignInResult result)
    {
        if (HttpContext.Session is null)
        {
            return;
        }

        var data = ExtractVerifiedData(result, form);
        var fullName = string.Join(" ", new[] { data.FirstName, data.Surname }.Where(s => !string.IsNullOrWhiteSpace(s))).Trim();

        var manager = data.ReportingHierarchy
            .OrderBy(h => h.Level)
            .FirstOrDefault(h => h.Level == 1)
            ?? data.ReportingHierarchy.OrderBy(h => h.Level).FirstOrDefault();

        var managerId = manager is null
            ? null
            : (!string.IsNullOrWhiteSpace(manager.HrNumber)
                ? manager.HrNumber
                : manager.EmployeeRid > 0 ? manager.EmployeeRid.ToString() : null);

        var managerName = manager is null
            ? null
            : (!string.IsNullOrWhiteSpace(manager.FullName)
                ? manager.FullName.Trim()
                : string.Join(" ", new[] { manager.FirstName, manager.Surname }.Where(s => !string.IsNullOrWhiteSpace(s))).Trim());

        var managerJobTitle = manager is null
            ? null
            : (!string.IsNullOrWhiteSpace(manager.JobTitle) ? manager.JobTitle.Trim() : manager.Occupation?.Trim());

        var managerDisplay = BuildManagerDisplay(manager);

        SetSession("VerifiedEmployeeNumber", data.HrNumber);
        SetSession("EmployeeNumber", data.HrNumber);
        SetSession("EmployeeRid", data.EmployeeRid?.ToString());
        SetSession("FullName", fullName);
        SetSession("FirstName", data.FirstName);
        SetSession("Surname", data.Surname);
        SetSession("Email", data.Email);
        SetSession("DateOfBirth", data.Dob?.ToString("yyyy-MM-dd"));
        SetSession("EmployeeAddress", data.Address);
        SetSession("IdNumber", data.IdNumber);
        SetSession("Cell", data.Cell);
        SetSession("Telephone", data.Telephone);
        SetSession("EmploymentDate", data.EmploymentDate?.ToString("yyyy-MM-dd"));
        SetSession("VerifiedAt", data.VerifiedAt?.ToString("O"));

        SetSession("Department", data.Department);
        SetSession("DepartmentRid", data.DepartmentRid?.ToString());

        SetSession("PositionDesignation", data.Occupation);
        SetSession("OccupationRid", data.OccupationRid?.ToString());

        SetSession("UserUid", data.UserUid);
        SetSession("UserType", data.UserType);
        SetSession("HasWfhModuleAccess", data.HasWfhModuleAccess?.ToString());
        SetSession("Practitioner", data.Practitioner);

        var assignedRole = result.Roles.FirstOrDefault() ?? PortalUserService.ApplicantRole;
        SetSession("RoleCode", assignedRole);

        SetSession("ManagerHodId", managerId);
        SetSession("ManagerHodDisplay", !string.IsNullOrWhiteSpace(managerName) ? managerName : managerDisplay);
        SetSession("ManagerFullName", managerName);
        SetSession("ManagerEmail", manager?.Email?.Trim());
        SetSession("ManagerHrNumber", manager?.HrNumber?.Trim());
        SetSession("ManagerOccupationRid", manager?.OccupationRid is > 0 ? manager.OccupationRid.ToString() : null);
        SetSession("ManagerDepartmentRid", manager?.DepartmentRid is > 0 ? manager.DepartmentRid.ToString() : null);
        SetSession("ManagerJobTitle", managerJobTitle);
        SetSession("ManagerEmployeeRid", manager?.EmployeeRid > 0 ? manager.EmployeeRid.ToString() : null);

        if (!string.IsNullOrWhiteSpace(data.SessionJson))
        {
            SetSession("VerifiedEmployeeJson", data.SessionJson);
        }
    }

    private void SetSession(string key, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            HttpContext.Session.SetString(key, value);
        }
    }

    private static VerifiedExtraction ExtractVerifiedData(PortalSignInResult result, VerifyEmployeeForm form)
    {
        var rawJson = FindRawSessionJson(result);
        string? sessionJson = null;
        string? hrNumber = null;
        string? firstName = null;
        string? surname = null;
        string? email = null;
        string? department = null;
        int? departmentRid = null;
        string? occupation = null;
        int? occupationRid = null;
        int? employeeRid = null;
        DateOnly? dob = null;
        DateOnly? employmentDate = null;
        DateTime? verifiedAt = null;
        string? address = null;
        string? idNumber = null;
        string? cell = null;
        string? telephone = null;
        string? userUid = null;
        string? userType = null;
        bool? hasWfhModuleAccess = null;
        string? practitioner = null;
        var hierarchy = new List<VerifiedReportingLevel>();

        if (!string.IsNullOrWhiteSpace(rawJson))
        {
            try
            {
                using var doc = JsonDocument.Parse(rawJson);
                var root = doc.RootElement;
                var sessionEl = root.TryGetProperty("session", out var s) && s.ValueKind == JsonValueKind.Object
                    ? s
                    : root;

                sessionJson = sessionEl.GetRawText();
                hrNumber = GetJsonString(sessionEl, "hrNumber", "employeeNumber");
                surname = GetJsonString(sessionEl, "surname");
                email = GetJsonString(sessionEl, "email");
                employeeRid = GetJsonInt(sessionEl, "employeeRid");
                userUid = GetJsonString(sessionEl, "userUid");
                userType = GetJsonString(sessionEl, "userType");
                hasWfhModuleAccess = GetJsonBool(sessionEl, "hasWfhModuleAccess");
                practitioner = GetJsonString(sessionEl, "practitioner");

                if (DateOnly.TryParse(GetJsonString(sessionEl, "dob"), out var parsedDob))
                    dob = parsedDob;

                if (DateTime.TryParse(GetJsonString(sessionEl, "verifiedAt"), out var parsedVerifiedAt))
                    verifiedAt = parsedVerifiedAt;

                if (sessionEl.TryGetProperty("profile", out var profileEl) &&
                    profileEl.ValueKind == JsonValueKind.Object)
                {
                    firstName ??= GetJsonString(profileEl, "firstName");
                    email ??= GetJsonString(profileEl, "email");
                    department ??= GetJsonString(profileEl, "department");
                    departmentRid ??= GetJsonInt(profileEl, "departmentRid");
                    occupation ??= GetJsonString(profileEl, "occupation", "positionDesignation");
                    occupationRid ??= GetJsonInt(profileEl, "occupationRid");
                    address ??= GetJsonString(profileEl, "address");
                    idNumber ??= GetJsonString(profileEl, "idNumber");
                    cell ??= GetJsonString(profileEl, "cell");
                    telephone ??= GetJsonString(profileEl, "tel");
                    if (DateOnly.TryParse(GetJsonString(profileEl, "employmentDate"), out var parsedEmploymentDate))
                        employmentDate = parsedEmploymentDate;
                }

                var hierarchyEl = sessionEl.TryGetProperty("reportingHierarchy", out var sh) && sh.ValueKind == JsonValueKind.Array
                    ? sh
                    : root.TryGetProperty("reportingHierarchy", out var rh) && rh.ValueKind == JsonValueKind.Array
                        ? rh
                        : default;

                if (hierarchyEl.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in hierarchyEl.EnumerateArray())
                    {
                        if (item.ValueKind != JsonValueKind.Object) continue;

                        hierarchy.Add(new VerifiedReportingLevel
                        {
                            Level = GetJsonInt(item, "level") ?? 0,
                            EmployeeRid = GetJsonInt(item, "employeeRid") ?? 0,
                            HrNumber = GetJsonString(item, "hrNumber"),
                            Title = GetJsonString(item, "title"),
                            FirstName = GetJsonString(item, "firstName"),
                            Surname = GetJsonString(item, "surname"),
                            FullName = GetJsonString(item, "fullName"),
                            Email = GetJsonString(item, "email"),
                            Phone = GetJsonString(item, "phone"),
                            MobilePhone = GetJsonString(item, "mobilePhone"),
                            Occupation = GetJsonString(item, "occupation"),
                            JobTitle = GetJsonString(item, "jobTitle"),
                            Department = GetJsonString(item, "department"),
                            OccupationRid = GetJsonInt(item, "occupationRid"),
                            DepartmentRid = GetJsonInt(item, "departmentRid"),
                            SupervisorEmpNum = GetJsonString(item, "supervisorEmpNum"),
                            SupervisorName = GetJsonString(item, "supervisorName")
                        });
                    }
                }
            }
            catch (JsonException)
            {
                // Fall back to reflection below
            }
        }

        object? sessionObj = GetProp(result, "Session") ?? GetProp(result, "Employee") ?? (object)result;
        object? profileObj = GetProp(sessionObj, "Profile") ?? GetProp(result, "Profile");

        hrNumber ??= GetString(sessionObj, "HrNumber", "EmployeeNumber")
            ?? GetString(result, "HrNumber", "EmployeeNumber")
            ?? form.EmployeeNumber;

        surname ??= GetString(sessionObj, "Surname")
            ?? GetString(result, "Surname")
            ?? form.Surname;

        firstName ??= GetString(profileObj, "FirstName")
            ?? GetString(sessionObj, "FirstName")
            ?? GetString(result, "FirstName");

        email ??= GetString(profileObj, "Email")
            ?? GetString(sessionObj, "Email", "NhlsEmail")
            ?? GetString(result, "Email", "NhlsEmail");

        department ??= GetString(profileObj, "Department")
            ?? GetString(sessionObj, "Department");

        if (departmentRid is null && int.TryParse(GetString(profileObj, "DepartmentRid") ?? GetString(sessionObj, "DepartmentRid"), out var dRid))
        {
            departmentRid = dRid;
        }

        occupation ??= GetString(profileObj, "Occupation", "PositionDesignation")
            ?? GetString(sessionObj, "Occupation", "PositionDesignation");

        if (occupationRid is null && int.TryParse(GetString(profileObj, "OccupationRid") ?? GetString(sessionObj, "OccupationRid"), out var oRid))
        {
            occupationRid = oRid;
        }

        if (employeeRid is null && int.TryParse(GetString(sessionObj, "EmployeeRid") ?? GetString(result, "EmployeeRid"), out var eRid))
        {
            employeeRid = eRid;
        }

        userUid ??= GetString(sessionObj, "UserUid") ?? GetString(result, "UserUid");
        userType ??= GetString(sessionObj, "UserType") ?? GetString(result, "UserType");
        practitioner ??= GetString(sessionObj, "Practitioner") ?? GetString(result, "Practitioner");

        if (hasWfhModuleAccess is null && bool.TryParse(GetString(sessionObj, "HasWfhModuleAccess") ?? GetString(result, "HasWfhModuleAccess"), out var wfh))
        {
            hasWfhModuleAccess = wfh;
        }

        dob ??= DateOnly.TryParse(GetString(sessionObj, "Dob", "DateOfBirth"), out var reflectedDob)
            ? reflectedDob : null;
        employmentDate ??= DateOnly.TryParse(GetString(profileObj, "EmploymentDate"), out var reflectedEmploymentDate)
            ? reflectedEmploymentDate : null;
        verifiedAt ??= DateTime.TryParse(GetString(sessionObj, "VerifiedAt"), out var reflectedVerifiedAt)
            ? reflectedVerifiedAt : null;

        address ??= GetString(profileObj, "Address") ?? GetString(sessionObj, "Address");
        idNumber ??= GetString(profileObj, "IdNumber") ?? GetString(sessionObj, "IdNumber");
        cell ??= GetString(profileObj, "Cell") ?? GetString(sessionObj, "Cell");
        telephone ??= GetString(profileObj, "Tel", "Telephone") ?? GetString(sessionObj, "Tel", "Telephone");

        if (hierarchy.Count == 0 && GetProp(sessionObj, "ReportingHierarchy") is IEnumerable objHierarchy)
        {
            foreach (var item in objHierarchy)
            {
                if (item is null) continue;
                _ = int.TryParse(GetString(item, "Level"), out var lvl);
                _ = int.TryParse(GetString(item, "EmployeeRid"), out var empId);
                _ = int.TryParse(GetString(item, "OccupationRid"), out var hOccRid);
                _ = int.TryParse(GetString(item, "DepartmentRid"), out var hDeptRid);
                hierarchy.Add(new VerifiedReportingLevel
                {
                    Level = lvl,
                    EmployeeRid = empId,
                    HrNumber = GetString(item, "HrNumber"),
                    Title = GetString(item, "Title"),
                    FirstName = GetString(item, "FirstName"),
                    Surname = GetString(item, "Surname"),
                    FullName = GetString(item, "FullName"),
                    Email = GetString(item, "Email"),
                    Phone = GetString(item, "Phone"),
                    MobilePhone = GetString(item, "MobilePhone"),
                    Occupation = GetString(item, "Occupation"),
                    JobTitle = GetString(item, "JobTitle"),
                    Department = GetString(item, "Department"),
                    OccupationRid = hOccRid > 0 ? hOccRid : null,
                    DepartmentRid = hDeptRid > 0 ? hDeptRid : null,
                    SupervisorEmpNum = GetString(item, "SupervisorEmpNum"),
                    SupervisorName = GetString(item, "SupervisorName")
                });
            }
        }

        return new VerifiedExtraction(
            sessionJson,
            hrNumber,
            firstName,
            surname,
            email,
            department,
            departmentRid,
            occupation,
            occupationRid,
            employeeRid,
            hierarchy,
            dob,
            employmentDate,
            address,
            idNumber,
            cell,
            telephone,
            verifiedAt,
            userUid,
            userType,
            hasWfhModuleAccess,
            practitioner);
    }

    private static string? BuildManagerDisplay(VerifiedReportingLevel? manager)
    {
        if (manager is null)
        {
            return null;
        }

        var name = !string.IsNullOrWhiteSpace(manager.FullName)
            ? manager.FullName
            : string.Join(" ", new[] { manager.FirstName, manager.Surname }.Where(s => !string.IsNullOrWhiteSpace(s))).Trim();

        var occ = !string.IsNullOrWhiteSpace(manager.Occupation) ? manager.Occupation : manager.JobTitle;
        var details = string.Join(" · ", new[] { occ, manager.Email }.Where(s => !string.IsNullOrWhiteSpace(s)));

        if (string.IsNullOrWhiteSpace(name))
        {
            return string.IsNullOrWhiteSpace(details) ? null : details;
        }

        return string.IsNullOrWhiteSpace(details) ? name : $"{name} ({details})";
    }

    private static string? FindRawSessionJson(object? obj)
    {
        if (obj is null)
        {
            return null;
        }

        if (obj is string directStr && LooksLikeSessionJson(directStr))
        {
            return directStr;
        }

        foreach (var propName in new[] { "RawJson", "SessionJson", "Json", "ResponseJson", "PayloadJson" })
        {
            var val = GetString(obj, propName);
            if (!string.IsNullOrWhiteSpace(val) && val.TrimStart().StartsWith("{"))
            {
                return val;
            }
        }

        var visited = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var scanned = FindRawSessionJsonRecursive(obj, visited, depth: 0);
        if (!string.IsNullOrWhiteSpace(scanned))
        {
            return scanned;
        }

        var sessionProp = GetProp(obj, "Session");
        if (sessionProp is string s && !string.IsNullOrWhiteSpace(s) && s.TrimStart().StartsWith("{"))
        {
            return s;
        }

        if (sessionProp is not null)
        {
            try
            {
                return JsonSerializer.Serialize(sessionProp);
            }
            catch (JsonException)
            {
                // Ignore
            }
        }

        return null;
    }

    private static string? FindRawSessionJsonRecursive(object? current, HashSet<object> visited, int depth)
    {
        if (current is null || depth > 3)
        {
            return null;
        }

        if (current is string s)
        {
            return LooksLikeSessionJson(s) ? s : null;
        }

        if (!current.GetType().IsValueType && !visited.Add(current))
        {
            return null;
        }

        foreach (var prop in current.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (prop.GetIndexParameters().Length > 0) continue;

            object? val;
            try
            {
                val = prop.GetValue(current);
            }
            catch
            {
                continue;
            }

            if (val is null) continue;

            if (val is string strVal && LooksLikeSessionJson(strVal))
            {
                return strVal;
            }

            var nested = FindRawSessionJsonRecursive(val, visited, depth + 1);
            if (!string.IsNullOrWhiteSpace(nested))
            {
                return nested;
            }
        }

        return null;
    }

    private static bool LooksLikeSessionJson(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        var trimmed = text.Trim();
        if (!trimmed.StartsWith("{") || !trimmed.EndsWith("}")) return false;

        return trimmed.Contains("\"profile\"", StringComparison.OrdinalIgnoreCase)
            || trimmed.Contains("\"reportingHierarchy\"", StringComparison.OrdinalIgnoreCase)
            || trimmed.Contains("\"hrNumber\"", StringComparison.OrdinalIgnoreCase)
            || trimmed.Contains("\"session\"", StringComparison.OrdinalIgnoreCase);
    }

    private static string? GetJsonString(JsonElement element, params string[] names)
    {
        foreach (var name in names)
        {
            if (element.TryGetProperty(name, out var prop))
            {
                if (prop.ValueKind == JsonValueKind.String)
                {
                    var val = prop.GetString()?.Trim();
                    if (!string.IsNullOrWhiteSpace(val)) return val;
                }
                else if (prop.ValueKind == JsonValueKind.Number)
                {
                    return prop.GetRawText();
                }
            }
        }
        return null;
    }

    private static int? GetJsonInt(JsonElement element, params string[] names)
    {
        foreach (var name in names)
        {
            if (element.TryGetProperty(name, out var prop))
            {
                if (prop.ValueKind == JsonValueKind.Number && prop.TryGetInt32(out var n))
                {
                    return n;
                }
                if (prop.ValueKind == JsonValueKind.String && int.TryParse(prop.GetString(), out var parsed))
                {
                    return parsed;
                }
            }
        }
        return null;
    }

    private static bool? GetJsonBool(JsonElement element, params string[] names)
    {
        foreach (var name in names)
        {
            if (element.TryGetProperty(name, out var prop))
            {
                if (prop.ValueKind == JsonValueKind.True) return true;
                if (prop.ValueKind == JsonValueKind.False) return false;
                if (prop.ValueKind == JsonValueKind.String && bool.TryParse(prop.GetString(), out var parsed))
                {
                    return parsed;
                }
            }
        }
        return null;
    }

    private static object? GetProp(object? obj, string propertyName)
    {
        if (obj is null)
        {
            return null;
        }

        var prop = obj.GetType().GetProperty(
            propertyName,
            BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);

        return prop?.GetValue(obj);
    }

    private static string? GetString(object? obj, params string[] propertyNames)
    {
        if (obj is null)
        {
            return null;
        }

        foreach (var name in propertyNames)
        {
            var val = GetProp(obj, name);
            if (val is not null)
            {
                var str = val.ToString()?.Trim();
                if (!string.IsNullOrWhiteSpace(str))
                {
                    return str;
                }
            }
        }

        return null;
    }

    private sealed record VerifiedExtraction(
        string? SessionJson,
        string? HrNumber,
        string? FirstName,
        string? Surname,
        string? Email,
        string? Department,
        int? DepartmentRid,
        string? Occupation,
        int? OccupationRid,
        int? EmployeeRid,
        List<VerifiedReportingLevel> ReportingHierarchy,
        DateOnly? Dob,
        DateOnly? EmploymentDate,
        string? Address,
        string? IdNumber,
        string? Cell,
        string? Telephone,
        DateTime? VerifiedAt,
        string? UserUid,
        string? UserType,
        bool? HasWfhModuleAccess,
        string? Practitioner);
}