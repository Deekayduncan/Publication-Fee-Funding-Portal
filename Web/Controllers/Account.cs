using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Service.Identity;
using Web.Models;
using Web.Security;

namespace Web.Controllers;

public class AccountController : Controller
{
    private readonly IPortalUserService _users;
    private readonly AzureAdOptions _azureAd;

    public AccountController(IPortalUserService users, IOptions<AzureAdOptions> azureAd)
    {
        _users = users;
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

        await SignInPortalUserAsync(result);
        return RedirectToAction("Index", "Home");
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
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToAction(nameof(Index));
    }

    private Task SignInPortalUserAsync(PortalSignInResult result)
    {
        var identity = new ClaimsIdentity(PortalClaims.Create(result), CookieAuthenticationDefaults.AuthenticationScheme);
        return HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(identity));
    }
}
