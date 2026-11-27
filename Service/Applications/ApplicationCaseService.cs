using Data.Persistence;

namespace Service.Applications;

public sealed class ApplicationCaseService : IApplicationCaseService
{
    public ApplicationCaseService(ApcDbContext database)
    {
        ArgumentNullException.ThrowIfNull(database);
    }
}
