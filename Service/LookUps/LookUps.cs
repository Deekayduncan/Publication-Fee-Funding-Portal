using Data.Persistence;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Service.LookUps;

namespace Service.Lookups;

public sealed class LookupService : ILookupService
{
    private readonly ApcDbContext _database;

    public LookupService(ApcDbContext database)
    {
        _database = database;
    }

    public async Task<IReadOnlyList<SelectListItem>> GetOptionsAsync(
        string familyName,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(familyName))
        {
            return [];
        }

        var normalizedFamily = familyName.Trim();

        return await (
            from item in _database.LookupItems.AsNoTracking()
            join family in _database.LookupFamilies.AsNoTracking()
                on item.FamilyId equals family.Id
            where family.Name == normalizedFamily
                && family.Active
                && item.IsActive
            orderby item.Name
            select new SelectListItem
            {
                Value = item.RId.ToString(),
                Text = item.Name
            })
            .ToListAsync(cancellationToken);
    }
}