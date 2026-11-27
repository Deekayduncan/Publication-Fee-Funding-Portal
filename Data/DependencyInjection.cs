using Data.Persistence;
using Data.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Data;

public static class DependencyInjection
{
    public const string ConnectionStringName = "PublicationFeeFundingPortal";

    public static IServiceCollection AddData(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString(ConnectionStringName);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                $"Connection string '{ConnectionStringName}' is missing. Add it to secrets.json. QA uses database PublicationFeeFundingPortalQA.");
        }

        services.AddDbContext<ApcDbContext>(options => options.UseSqlServer(connectionString));
        services.AddScoped<IPortalUserRepository, PortalUserRepository>();
        return services;
    }
}
