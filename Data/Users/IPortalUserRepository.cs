namespace Data.Users;

public interface IPortalUserRepository
{
    Task<PortalUserRecord?> FindByEmployeeNumberAsync(string employeeNumber, CancellationToken cancellationToken);

    Task<PortalUserRecord?> FindByExternalSubjectAsync(string authProvider, string externalSubjectId, CancellationToken cancellationToken);

    Task<PortalUserRecord> SaveAsync(PortalUserRecord user, CancellationToken cancellationToken);

    Task<IReadOnlyList<string>> GetRoleCodesAsync(int userId, CancellationToken cancellationToken);

    Task EnsureRoleAsync(int userId, string roleCode, CancellationToken cancellationToken);

    Task<IReadOnlyList<PortalUserRecord>> ListAsync(CancellationToken cancellationToken);
}
