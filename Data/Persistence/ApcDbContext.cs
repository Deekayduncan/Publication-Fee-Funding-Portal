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
    public DbSet<LookupFamilyEntity> LookupFamilies => Set<LookupFamilyEntity>();

    public DbSet<LookupItemEntity> LookupItems => Set<LookupItemEntity>();
    public DbSet<ApplicationHeaderEntity> Applications => Set<ApplicationHeaderEntity>();
    public DbSet<EmployeeProfileEntity> EmployeeProfiles => Set<EmployeeProfileEntity>();
    public DbSet<ApplicationApplicantEntity> ApplicationApplicants => Set<ApplicationApplicantEntity>();
    public DbSet<ApplicationArticleEntity> ApplicationArticles => Set<ApplicationArticleEntity>();
    public DbSet<AuthorEntity> Authors => Set<AuthorEntity>();
    public DbSet<ApplicationJournalEntity> ApplicationJournals => Set<ApplicationJournalEntity>();
    public DbSet<ApplicationFeeEntity> ApplicationFees => Set<ApplicationFeeEntity>();
    public DbSet<CofundingSourceEntity> CofundingSources => Set<CofundingSourceEntity>();
    public DbSet<ConflictDeclarationEntity> ConflictDeclarations => Set<ConflictDeclarationEntity>();
    public DbSet<AttachmentEntity> Attachments => Set<AttachmentEntity>();
    public DbSet<AttachmentVersionEntity> AttachmentVersions => Set<AttachmentVersionEntity>();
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
            entity.Property(user => user.Department).HasMaxLength(200);
            entity.Property(user => user.Occupation).HasMaxLength(200);
            entity.Property(user => user.ManagerFullName).HasMaxLength(200);
            entity.Property(user => user.ManagerEmail).HasMaxLength(256);
            entity.Property(user => user.ManagerHrNumber).HasMaxLength(30);
            entity.Property(user => user.ManagerJobTitle).HasMaxLength(200);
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
        modelBuilder.Entity<LookupFamilyEntity>(entity =>
        {
            entity.ToTable("sys_lkUps_family");
            entity.HasKey(f => f.Id);
            entity.Property(f => f.Name).HasMaxLength(100).IsRequired();
            entity.Property(f => f.Description).HasMaxLength(250);
            entity.Property(f => f.CreatedBy).HasMaxLength(100);
            entity.Property(f => f.UpdatedBy).HasMaxLength(100);
        });

        modelBuilder.Entity<LookupItemEntity>(entity =>
        {
            entity.ToTable("sys_lkUps");
            entity.HasKey(u => u.RId);
            entity.Property(u => u.Name).HasMaxLength(150).IsRequired();
            entity.Property(u => u.Description).HasMaxLength(250);
            entity.Property(u => u.CreatedBy).HasMaxLength(100);
            entity.Property(u => u.UpdatedBy).HasMaxLength(100);

            entity.HasOne(u => u.Family)
                .WithMany(f => f.Items)
                .HasForeignKey(u => u.FamilyId);
        });
       
        modelBuilder.Entity<EmployeeProfileEntity>(e =>
        {
            e.ToTable("EmployeeProfile", "apc");
            e.HasKey(x => x.EmployeeProfileId);
        });

        modelBuilder.Entity<ApplicationApplicantEntity>(e =>
        {
            e.ToTable("ApplicationApplicant", "apc");
            e.HasKey(x => x.ApplicationApplicantId);
        });
        modelBuilder.Entity<ApplicationHeaderEntity>(e =>
        {
            e.ToTable("Application", "apc");
            e.HasKey(x => x.ApplicationId);

            // Ignore columns not yet confirmed in [apc].[Application]
            e.Ignore(x => x.ReferenceNumber);
            e.Ignore(x => x.Status);
            e.Ignore(x => x.AccuracyDeclaration);
            e.Ignore(x => x.OtherFundingDeclaration);
            e.Ignore(x => x.NoDuplicateClaimDeclaration);
            e.Ignore(x => x.PublicationEthicsDeclaration);
            e.Ignore(x => x.PopiaConsentDeclaration);
            e.Ignore(x => x.ConflictOfInterest);
            e.Ignore(x => x.ConflictOfInterestDetails);
            e.Ignore(x => x.ElectronicSignatureName);
            e.Ignore(x => x.ElectronicSignatureDate);
            e.Ignore(x => x.ElectronicSignatureAffirmation);
            e.Ignore(x => x.UpdatedAt);
        });
        modelBuilder.Entity<EmployeeProfileEntity>(e =>
        {
            e.ToTable("EmployeeProfile", "apc");
            e.HasKey(x => x.EmployeeProfileId);
        });

        modelBuilder.Entity<ApplicationApplicantEntity>(e =>
        {
            e.ToTable("ApplicationApplicant", "apc");
            e.HasKey(x => x.ApplicationApplicantId);
        });

        modelBuilder.Entity<ApplicationArticleEntity>(e =>
        {
            e.ToTable("ApplicationArticle", "apc");
            e.HasKey(x => x.ApplicationArticleId);
        });

        modelBuilder.Entity<AuthorEntity>(e =>
        {
            e.ToTable("Author", "apc");
            e.HasKey(x => x.AuthorId);
        });

        modelBuilder.Entity<ApplicationJournalEntity>(e =>
        {
            e.ToTable("ApplicationJournal", "apc");
            e.HasKey(x => x.ApplicationJournalId);
        });

        modelBuilder.Entity<ApplicationFeeEntity>(e =>
        {
            e.ToTable("ApplicationFee", "apc");
            e.HasKey(x => x.ApplicationFeeId);
            e.Property(x => x.CurrencyCode).HasMaxLength(3).IsFixedLength();
        });

        modelBuilder.Entity<CofundingSourceEntity>(e =>
        {
            e.ToTable("CofundingSource", "apc");
            e.HasKey(x => x.CofundingSourceId);
            e.Property(x => x.CurrencyCode).HasMaxLength(3).IsFixedLength();
        });

        modelBuilder.Entity<ConflictDeclarationEntity>(e =>
        {
            e.ToTable("ConflictDeclaration", "apc");
            e.HasKey(x => x.ConflictDeclarationId);
        });

        modelBuilder.Entity<AttachmentEntity>(e =>
        {
            e.ToTable("Attachment", "apc");
            e.HasKey(x => x.AttachmentId);
            e.HasMany(x => x.Versions)
                .WithOne(v => v.Attachment)
                .HasForeignKey(v => v.AttachmentId);
        });

        modelBuilder.Entity<AttachmentVersionEntity>(e =>
        {
            e.ToTable("AttachmentVersion", "apc");
            e.HasKey(x => x.AttachmentVersionId);
            e.Property(x => x.Sha256).HasMaxLength(64).IsFixedLength();
        });
    }
}
