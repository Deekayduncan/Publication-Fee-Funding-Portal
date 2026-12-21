using Data;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Service.Applications;
using Service.Identity;
using Service.Lookups;
using Service.LookUps;
using Service.Notifications;

namespace Service;

public static class DependencyInjection
{
    public static IServiceCollection AddPortal(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddData(configuration);
        services.Configure<UserVerificationOptions>(configuration.GetSection("UserVerification"));
        services.Configure<AzureAdOptions>(configuration.GetSection("AzureAd"));
        services.AddHttpClient<IEmployeeVerificationClient, NicdEmployeeVerificationClient>();
        services.AddScoped<IApplicationCaseService, ApplicationCaseService>();
        services.AddScoped<IPortalUserService, PortalUserService>();
        services.AddScoped<IReminderRunner, ReminderRunner>();
        services.AddScoped<ILookupService, LookupService>();
        return services;
    }
}
