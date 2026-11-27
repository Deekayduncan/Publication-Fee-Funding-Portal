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

    public DbSet<PortalUserEntity> PortalUsers => Set<PortalUserEntity>();

    public DbSet<RoleEntity> Roles => Set<RoleEntity>();

    public DbSet<UserRoleEntity> UserRoles => Set<UserRoleEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("apc");

        modelBuilder.Entity<PortalUserEntity>(entity =>
        {
            entity.ToTable("AppUser");
            entity.HasKey(user => user.UserId);
            entity.Property(user => user.EmployeeNumber).HasMaxLength(30);
            entity.Property(user => user.FullName).HasMaxLength(200).IsRequired();
            entity.Property(user => user.Email).HasMaxLength(256);
            entity.Property(user => user.ExternalSubjectId).HasMaxLength(200);
            entity.Property(user => user.AuthProvider).HasMaxLength(20).IsRequired();
        });

        modelBuilder.Entity<RoleEntity>(entity =>
        {
            entity.ToTable("Role");
            entity.HasKey(role => role.RoleId);
            entity.Property(role => role.Code).HasMaxLength(40).IsRequired();
        });

        modelBuilder.Entity<UserRoleEntity>(entity =>
        {
            entity.ToTable("UserRole");
            entity.HasKey(userRole => userRole.UserRoleId);
        });
    }
}
