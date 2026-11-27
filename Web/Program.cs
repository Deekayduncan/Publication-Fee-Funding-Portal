using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Service;
using Service.Identity;
using System.Security.Claims;

var builder = WebApplication.CreateBuilder(args);

builder.Configuration.AddJsonFile(
    Path.GetFullPath(Path.Combine(builder.Environment.ContentRootPath, "..", "secrets.json")),
    optional: false,
    reloadOnChange: true);

builder.Services.AddControllersWithViews();
builder.Services.AddPortal(builder.Configuration);

var authentication = builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Account";
        options.AccessDeniedPath = "/Account/AdminLogin";
        options.SlidingExpiration = true;
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.Cookie.Name = "ApcPortal";
    });

var azureAd = builder.Configuration.GetSection("AzureAd").Get<AzureAdOptions>() ?? new AzureAdOptions();
if (azureAd.IsConfigured)
{
    authentication.AddOpenIdConnect(OpenIdConnectDefaults.AuthenticationScheme, options =>
    {
        var instance = azureAd.Instance.TrimEnd('/') + "/";
        options.Authority = $"{instance}{azureAd.TenantId}/v2.0";
        options.ClientId = azureAd.ClientId;
        options.ClientSecret = azureAd.ClientSecret;
        options.CallbackPath = string.IsNullOrWhiteSpace(azureAd.CallbackPath) ? "/signin-oidc" : azureAd.CallbackPath;
        options.ResponseType = OpenIdConnectResponseType.Code;
        options.SignInScheme = CookieAuthenticationDefaults.AuthenticationScheme;
        options.SaveTokens = false;
        options.Scope.Add("email");
        options.GetClaimsFromUserInfoEndpoint = true;
        options.TokenValidationParameters.NameClaimType = "name";
        options.Events.OnTokenValidated = async context =>
        {
            var principal = context.Principal;
            var subject = principal?.FindFirst("oid")?.Value
                ?? principal?.FindFirst("http://schemas.microsoft.com/identity/claims/objectidentifier")?.Value;
            var name = principal?.FindFirst("name")?.Value
                ?? principal?.FindFirst(ClaimTypes.Name)?.Value;
            var email = principal?.FindFirst("preferred_username")?.Value
                ?? principal?.FindFirst(ClaimTypes.Email)?.Value
                ?? principal?.FindFirst("email")?.Value;

            var users = context.HttpContext.RequestServices.GetRequiredService<IPortalUserService>();
            var result = await users.SignInWithEntraAsync(subject ?? "", name, email, context.HttpContext.RequestAborted);
            if (!result.Succeeded)
            {
                context.Fail(result.Error ?? "Administrator sign-in failed.");
                return;
            }

            var identity = new ClaimsIdentity(Web.Security.PortalClaims.Create(result), CookieAuthenticationDefaults.AuthenticationScheme);
            context.Principal = new ClaimsPrincipal(identity);
        };
    });
}

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Account}/{action=Index}/{id?}")
    .WithStaticAssets();

app.Run();
