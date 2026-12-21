
//using System;
//using System.Collections.Generic;
//using System.Linq;
//using System.Security.Claims;
//using System.Text.Json;
//using System.Threading;
//using System.Threading.Tasks;

//using Microsoft.AspNetCore.Http;
//using Microsoft.AspNetCore.Http.Features;
//using Microsoft.AspNetCore.Mvc;
//using Microsoft.AspNetCore.Mvc.Rendering;

//using Web.Models;

//namespace Web.Controllers
//{
//    public class ApplicantController : Controller
//    {
//        private readonly JsonSerializerOptions _jsonOptions =
//            new JsonSerializerOptions
//            {
//                PropertyNameCaseInsensitive = true
//            };

//        // ==========================================
//        // GET: APPLICANT PROFILE
//        // ==========================================

//        [HttpGet]
//        public IActionResult Index(string? employeeNumber = null)
//        {
//            var model = new ApplicantProfileViewModel();

//            // Load dropdown/reference information first.
//            PopulateReferenceLists(model);

//            // Populate all verified NHLS employee information.
//            PopulateKnownUserDetails(model, employeeNumber);

//            return View(model);
//        }


//        // ==========================================
//        // POST: APPLICANT PROFILE
//        // ==========================================

//        [HttpPost]
//        [ValidateAntiForgeryToken]
//        public async Task<IActionResult> Index(
//            ApplicantProfileViewModel model,
//            CancellationToken cancellationToken = default)
//        {
//            // Reload dropdowns after form submission.
//            PopulateReferenceLists(model);

//            // Restore verified employee information where
//            // the submitted form has not supplied a value.
//            PopulateKnownUserDetails(model, null);

//            if (!ModelState.IsValid)
//            {
//                return View(model);
//            }

//            // TODO:
//            // Persist applicant profile using your existing
//            // repository / service / database implementation.
//            //
//            // The original controller did not contain a database
//            // persistence implementation, so it is not invented here.

//            await Task.CompletedTask;

//            TempData["SuccessMessage"] =
//                "Applicant profile saved successfully.";

//            return RedirectToAction("Index", "Home");
//        }


//        // ==========================================
//        // SESSION HELPER
//        // ==========================================

//        private string? GetSessionValue(string key)
//        {
//            try
//            {
//                var session = HttpContext?
//                    .Features
//                    .Get<ISessionFeature>()?
//                    .Session;

//                if (session == null || !session.IsAvailable)
//                    return null;

//                return session.GetString(key);
//            }
//            catch (InvalidOperationException)
//            {
//                return null;
//            }
//        }


//        // ==========================================
//        // POPULATE VERIFIED EMPLOYEE INFORMATION
//        // ==========================================

//        private void PopulateKnownUserDetails(
//            ApplicantProfileViewModel model,
//            string? employeeNumber)
//        {
//            var verified = DeserializeVerifiedEmployee();

//            // --------------------------------------
//            // 1. EMPLOYEE NUMBER
//            // --------------------------------------

//            var empNo =
//                employeeNumber?.Trim()
//                ?? GetSessionValue("VerifiedEmployeeNumber")
//                ?? GetSessionValue("EmployeeNumber")
//                ?? User.FindFirst("EmployeeNumber")?.Value
//                ?? verified?.HrNumber
//                ?? string.Empty;

//            if (!string.IsNullOrWhiteSpace(empNo))
//            {
//                model.EmployeeNumber = empNo;
//            }


//            // --------------------------------------
//            // 2. FIRST NAME AND SURNAME
//            // --------------------------------------

//            var firstName =
//                GetSessionValue("FirstName")
//                ?? verified?.Profile?.FirstName;

//            var surname =
//                GetSessionValue("Surname")
//                ?? verified?.Surname;

//            if (!string.IsNullOrWhiteSpace(firstName))
//                model.FirstName = firstName;

//            if (!string.IsNullOrWhiteSpace(surname))
//                model.Surname = surname;


//            // --------------------------------------
//            // 3. FULL NAME
//            // --------------------------------------

//            var jsonFullName = string.Join(
//                " ",
//                new[] { firstName, surname }
//                    .Where(x => !string.IsNullOrWhiteSpace(x))
//            ).Trim();

//            var fullName =
//                User.FindFirst("FullName")?.Value
//                ?? User.FindFirst(ClaimTypes.Name)?.Value
//                ?? GetSessionValue("FullName")
//                ?? jsonFullName;

//            if (!string.IsNullOrWhiteSpace(fullName))
//            {
//                model.FullName = fullName;
//            }


//            // --------------------------------------
//            // 4. EMAIL
//            // --------------------------------------

//            var email =
//                GetSessionValue("NhlsEmail")
//                ?? GetSessionValue("Email")
//                ?? User.FindFirst(ClaimTypes.Email)?.Value
//                ?? User.FindFirst("Email")?.Value
//                ?? verified?.Profile?.Email
//                ?? verified?.Email;

//            if (!string.IsNullOrWhiteSpace(email))
//            {
//                model.NhlsEmail = email;
//            }


//            // --------------------------------------
//            // 5. EMPLOYEE RID
//            // --------------------------------------

//            if (verified?.EmployeeRid > 0)
//            {
//                model.EmployeeRid = verified.EmployeeRid;
//            }
//            else if (int.TryParse(
//                GetSessionValue("EmployeeRid"),
//                out var employeeRid))
//            {
//                model.EmployeeRid = employeeRid;
//            }


//            // --------------------------------------
//            // 6. DATE OF BIRTH
//            // --------------------------------------

//            if (verified?.Dob.HasValue == true)
//            {
//                model.DateOfBirth = verified.Dob;
//            }
//            else if (DateOnly.TryParse(
//                GetSessionValue("DateOfBirth"),
//                out var dob))
//            {
//                model.DateOfBirth = dob;
//            }


//            // --------------------------------------
//            // 7. EMPLOYMENT DATE
//            // --------------------------------------

//            if (verified?.Profile?.EmploymentDate.HasValue == true)
//            {
//                model.EmploymentDate =
//                    verified.Profile.EmploymentDate;
//            }
//            else if (DateOnly.TryParse(
//                GetSessionValue("EmploymentDate"),
//                out var employmentDate))
//            {
//                model.EmploymentDate = employmentDate;
//            }


//            // --------------------------------------
//            // 8. PERSONAL INFORMATION
//            // --------------------------------------

//            model.Address =
//                GetSessionValue("Address")
//                ?? verified?.Profile?.Address;

//            model.IdNumber =
//                GetSessionValue("IdNumber")
//                ?? verified?.Profile?.IdNumber;

//            model.Cell =
//                GetSessionValue("Cell")
//                ?? verified?.Profile?.Cell;

//            model.Telephone =
//                GetSessionValue("Telephone")
//                ?? verified?.Profile?.Tel;


//            // --------------------------------------
//            // 9. DEPARTMENT / DISCIPLINE
//            // --------------------------------------

//            var deptName =
//                (GetSessionValue("Department")
//                ?? verified?.Profile?.Department)?.Trim();

//            var deptRid =
//                (GetSessionValue("DepartmentRid")
//                ?? verified?.Profile?.DepartmentRid?.ToString())?.Trim();

//            model.Department = deptName;

//            if (int.TryParse(deptRid, out var departmentRid))
//            {
//                model.DepartmentRid = departmentRid;
//            }

//            var deptList = model.Departments?.ToList()
//                ?? new List<SelectListItem>();

//            if (!string.IsNullOrWhiteSpace(deptName) ||
//                !string.IsNullOrWhiteSpace(deptRid))
//            {
//                var existing = deptList.FirstOrDefault(d =>
//                    (!string.IsNullOrWhiteSpace(deptRid) &&
//                     string.Equals(
//                         d.Value,
//                         deptRid,
//                         StringComparison.OrdinalIgnoreCase))
//                    ||
//                    (!string.IsNullOrWhiteSpace(deptName) &&
//                     (string.Equals(
//                         d.Value,
//                         deptName,
//                         StringComparison.OrdinalIgnoreCase)
//                      ||
//                      string.Equals(
//                         d.Text,
//                         deptName,
//                         StringComparison.OrdinalIgnoreCase)))
//                );

//                if (existing == null)
//                {
//                    // This preserves the HR department information
//                    // for display, but does not claim that its RID
//                    // is a portal database department ID.

//                    existing = new SelectListItem
//                    {
//                        Value = !string.IsNullOrWhiteSpace(deptRid)
//                            ? deptRid
//                            : deptName!,
//                        Text = deptName ?? deptRid!
//                    };

//                    deptList.Insert(0, existing);
//                }

//                model.Departments = deptList;

//                if (string.IsNullOrWhiteSpace(model.DepartmentId))
//                {
//                    model.DepartmentId = existing.Value;
//                }
//            }
//            else
//            {
//                model.Departments = deptList;
//            }


//            // --------------------------------------
//            // 10. POSITION / DESIGNATION
//            // --------------------------------------

//            var position =
//                (GetSessionValue("PositionDesignation")
//                ?? verified?.Profile?.Occupation)?.Trim();

//            if (!string.IsNullOrWhiteSpace(position))
//            {
//                model.PositionDesignation = position;
//            }

//            var occupationRid =
//                GetSessionValue("OccupationRid")
//                ?? verified?.Profile?.OccupationRid?.ToString();

//            if (int.TryParse(occupationRid, out var occupationId))
//            {
//                model.OccupationRid = occupationId;
//            }


//            // --------------------------------------
//            // 11. MANAGER / HOD
//            // --------------------------------------

//            var manager = verified?.ReportingHierarchy?
//                .OrderBy(x => x.Level)
//                .FirstOrDefault(x => x.Level == 1)
//                ?? verified?.ReportingHierarchy?
//                    .OrderBy(x => x.Level)
//                    .FirstOrDefault();

//            if (manager != null)
//            {
//                model.ManagerHodId =
//                    GetSessionValue("ManagerHodId")
//                    ?? manager.HrNumber
//                    ?? manager.EmployeeRid.ToString();

//                var managerName =
//                    manager.FullName
//                    ?? string.Join(
//                        " ",
//                        new[] { manager.FirstName, manager.Surname }
//                            .Where(x => !string.IsNullOrWhiteSpace(x))
//                    ).Trim();

//                var managerOccupation =
//                    manager.Occupation
//                    ?? manager.JobTitle;

//                var managerDetails = string.Join(
//                    " · ",
//                    new[]
//                    {
//                        managerOccupation,
//                        manager.Email,
//                        manager.MobilePhone
//                    }.Where(x => !string.IsNullOrWhiteSpace(x))
//                );

//                model.ManagerHodDisplay =
//                    GetSessionValue("ManagerHodDisplay")
//                    ?? (!string.IsNullOrWhiteSpace(managerName)
//                        ? string.IsNullOrWhiteSpace(managerDetails)
//                            ? managerName
//                            : $"{managerName} ({managerDetails})"
//                        : managerDetails);
//            }
//            else
//            {
//                model.ManagerHodId =
//                    GetSessionValue("ManagerHodId")
//                    ?? model.ManagerHodId;

//                model.ManagerHodDisplay =
//                    GetSessionValue("ManagerHodDisplay")
//                    ?? model.ManagerHodDisplay;
//            }


//            // --------------------------------------
//            // 12. COMPLETE REPORTING HIERARCHY
//            // --------------------------------------

//            if (verified?.ReportingHierarchy != null)
//            {
//                model.ReportingHierarchy =
//                    verified.ReportingHierarchy
//                        .OrderBy(x => x.Level)
//                        .Select(x => new VerifiedReportingLevel
//                        {
//                            Level = x.Level,
//                            EmployeeRid = x.EmployeeRid,
//                            HrNumber = x.HrNumber,
//                            Title = x.Title,
//                            FirstName = x.FirstName,
//                            Surname = x.Surname,
//                            FullName = x.FullName,
//                            Email = x.Email,
//                            Phone = x.Phone,
//                            MobilePhone = x.MobilePhone,
//                            Occupation = x.Occupation,
//                            JobTitle = x.JobTitle,
//                            Department = x.Department,
//                            OccupationRid = x.OccupationRid,
//                            DepartmentRid = x.DepartmentRid,
//                            SupervisorEmpNum = x.SupervisorEmpNum,
//                            SupervisorName = x.SupervisorName
//                        })
//                        .ToList();
//            }


//            // --------------------------------------
//            // 13. OTHER EXISTING PROFILE FIELDS
//            // --------------------------------------

//            if (string.IsNullOrWhiteSpace(model.BusinessUnitId))
//            {
//                model.BusinessUnitId =
//                    GetSessionValue("BusinessUnitId")
//                    ?? string.Empty;
//            }

//            if (string.IsNullOrWhiteSpace(model.ProvinceSiteId))
//            {
//                model.ProvinceSiteId =
//                    GetSessionValue("ProvinceSiteId")
//                    ?? string.Empty;
//            }

//            if (string.IsNullOrWhiteSpace(model.Orcid))
//            {
//                model.Orcid =
//                    GetSessionValue("Orcid")
//                    ?? string.Empty;
//            }
//        }


//        // ==========================================
//        // DESERIALIZE COMPLETE NHLS RESPONSE
//        // ==========================================

//        private VerifiedEmployeeSessionData? DeserializeVerifiedEmployee()
//        {
//            var rawJson = GetSessionValue("VerifiedEmployeeJson");

//            if (string.IsNullOrWhiteSpace(rawJson))
//            {
//                return null;
//            }

//            try
//            {
//                // Supports the complete API response:
//                // { "success": true, "session": { ... } }
//                var payload =
//                    JsonSerializer.Deserialize<VerifiedEmployeePayload>(
//                        rawJson,
//                        _jsonOptions
//                    );

//                if (payload?.Session != null)
//                {
//                    return payload.Session;
//                }

//                // Also supports storing just the session object:
//                // { "hrNumber": "...", "profile": { ... } }
//                return JsonSerializer.Deserialize<VerifiedEmployeeSessionData>(
//                    rawJson,
//                    _jsonOptions
//                );
//            }
//            catch (JsonException)
//            {
//                return null;
//            }
//        }


//        // ==========================================
//        // REFERENCE / DROPDOWN LISTS
//        // ==========================================

//        private void PopulateReferenceLists(
//            ApplicantProfileViewModel model)
//        {
//            model.BusinessUnits ??= new List<SelectListItem>();
//            model.Departments ??= new List<SelectListItem>();
//            model.ProvinceSites ??= new List<SelectListItem>();
//            model.Positions ??= new List<SelectListItem>();

//            model.PublicationTypes ??= new List<SelectListItem>();
//            model.ManuscriptStatuses ??= new List<SelectListItem>();
//            model.AuthorPositions ??= new List<SelectListItem>();

//            model.OpenAccessModels ??= new List<SelectListItem>();
//            model.IndexingClaimOptions ??= new List<SelectListItem>();
//            model.ScreeningOutcomes ??= new List<SelectListItem>();

//            model.Currencies ??= new List<SelectListItem>();
//            model.CostCentres ??= new List<SelectListItem>();
//        }
//    }
//}
