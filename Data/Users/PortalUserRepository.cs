using Data.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Data.Users;

public sealed class PortalUserRepository : IPortalUserRepository
{
    private readonly ApcDbContext _database;

    public PortalUserRepository(ApcDbContext database)
    {
        _database = database;
    }

    public async Task<PortalUserRecord?> FindByEmployeeNumberAsync(string employeeNumber, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(employeeNumber))
        {
            return null;
        }

        var normalizedEmployeeNumber = employeeNumber.Trim();

        var user = await _database.PortalUsers
            .AsNoTracking()
            .FirstOrDefaultAsync(item => item.EmployeeNumber == normalizedEmployeeNumber, cancellationToken);

        return user is null ? null : await ToRecordAsync(user, cancellationToken);
    }

    public async Task<PortalUserRecord?> FindByExternalSubjectAsync(
        string authProvider,
        string externalSubjectId,
        CancellationToken cancellationToken)
    {
        var user = await _database.PortalUsers
            .AsNoTracking()
            .FirstOrDefaultAsync(
                item => item.AuthProvider == authProvider && item.ExternalSubjectId == externalSubjectId,
                cancellationToken);

        return user is null ? null : await ToRecordAsync(user, cancellationToken);
    }

    public async Task<PortalUserRecord> SaveAsync(PortalUserRecord user, CancellationToken cancellationToken)
    {
        PortalUserEntity entity;
        if (user.UserId == 0)
        {
            entity = new PortalUserEntity();
            _database.PortalUsers.Add(entity);
        }
        else
        {
            entity = await _database.PortalUsers.FirstAsync(item => item.UserId == user.UserId, cancellationToken);
        }

        entity.EmployeeNumber = user.EmployeeNumber;
        entity.FullName = user.FullName;
        entity.Email = user.Email;
        entity.Address = user.Address;
        entity.Department = user.Department;
        entity.Occupation = user.Occupation;
        entity.ExternalSubjectId = user.ExternalSubjectId;
        entity.AuthProvider = user.AuthProvider;
        entity.IsActive = user.IsActive;
        entity.CreatedAt = user.UserId == 0 ? user.CreatedAt : entity.CreatedAt;
        entity.LastLoginAt = user.LastLoginAt;

        await _database.SaveChangesAsync(cancellationToken);
        return await ToRecordAsync(entity, cancellationToken);
    }

    public async Task<IReadOnlyList<string>> GetRoleCodesAsync(int userId, CancellationToken cancellationToken)
    {
        return await (
            from userRole in _database.UserRoles.AsNoTracking()
            join role in _database.Roles.AsNoTracking() on userRole.RoleId equals role.RoleId
            where userRole.UserId == userId && userRole.IsActive && role.IsActive
            orderby role.Code
            select role.Code)
            .ToListAsync(cancellationToken);
    }

    public async Task EnsureRoleAsync(int userId, string roleCode, CancellationToken cancellationToken)
    {
        var roleId = await _database.Roles
            .Where(role => role.Code == roleCode && role.IsActive)
            .Select(role => role.RoleId)
            .FirstOrDefaultAsync(cancellationToken);

        if (roleId == 0)
        {
            return;
        }

        var alreadyAssigned = await _database.UserRoles.AnyAsync(
            item => item.UserId == userId && item.RoleId == roleId && item.IsActive,
            cancellationToken);

        if (alreadyAssigned)
        {
            return;
        }

        _database.UserRoles.Add(new UserRoleEntity
        {
            UserId = userId,
            RoleId = roleId,
            AssignedAt = DateTime.UtcNow,
            IsActive = true
        });
        await _database.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<PortalUserRecord>> ListAsync(CancellationToken cancellationToken)
    {
        var users = await _database.PortalUsers
            .AsNoTracking()
            .OrderBy(user => user.FullName)
            .ToListAsync(cancellationToken);

        var roleRows = await (
            from userRole in _database.UserRoles.AsNoTracking()
            join role in _database.Roles.AsNoTracking() on userRole.RoleId equals role.RoleId
            where userRole.IsActive && role.IsActive
            select new { userRole.UserId, role.Code })
            .ToListAsync(cancellationToken);

        var rolesByUser = roleRows
            .GroupBy(row => row.UserId)
            .ToDictionary(group => group.Key, group => (IReadOnlyList<string>)group.Select(row => row.Code).Distinct().OrderBy(code => code).ToList());

        return users.Select(user => ToRecord(user, rolesByUser.GetValueOrDefault(user.UserId) ?? [])).ToList();
    }

    private async Task<PortalUserRecord> ToRecordAsync(PortalUserEntity user, CancellationToken cancellationToken)
    {
        var roles = await GetRoleCodesAsync(user.UserId, cancellationToken);
        return ToRecord(user, roles);
    }

    private static PortalUserRecord ToRecord(PortalUserEntity user, IReadOnlyList<string> roles) =>
        new()
        {
            UserId = user.UserId,
            EmployeeNumber = user.EmployeeNumber,
            FullName = user.FullName,
            Email = user.Email,
            Address = user.Address,
            Department = user.Department,
            Occupation = user.Occupation,
            ExternalSubjectId = user.ExternalSubjectId,
            AuthProvider = user.AuthProvider,
            IsActive = user.IsActive,
            CreatedAt = user.CreatedAt,
            LastLoginAt = user.LastLoginAt,
            Roles = roles
        };
}
