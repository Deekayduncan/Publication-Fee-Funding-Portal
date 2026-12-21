using Data.Persistence;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
namespace Service.LookUps
{
    public interface ILookupService
    {
        Task<IReadOnlyList<SelectListItem>> GetOptionsAsync(
            string familyName,
            CancellationToken cancellationToken = default);
    }
}
