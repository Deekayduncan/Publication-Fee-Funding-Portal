using Microsoft.EntityFrameworkCore;

namespace Data.Persistence;

/// <summary>
/// Maps to the apc schema. QA catalog is PublicationFeeFundingPortalQA. Production catalog is PublicationFeeFundingPortal.
/// Tables are created by Database/001_apc_portal_schema.sql, not by this context.
/// </summary>
public class ApcDbContext : DbContext
{
    public ApcDbContext(DbContextOptions<ApcDbContext> options)
        : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("apc");
    }
}
