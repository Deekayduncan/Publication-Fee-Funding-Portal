using Data;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Service.Applications;
using Service.Notifications;

namespace Service;

public static class DependencyInjection
{
    public static IServiceCollection AddPortal(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddData(configuration);
        services.AddScoped<IApplicationCaseService, ApplicationCaseService>();
        services.AddScoped<IReminderRunner, ReminderRunner>();
        return services;
    }
}
