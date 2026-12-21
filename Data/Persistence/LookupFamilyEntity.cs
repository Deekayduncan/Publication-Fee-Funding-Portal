namespace Data.Persistence;

public sealed class LookupFamilyEntity
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    public bool Active { get; set; } = true;

    public string? CreatedBy { get; set; }

    public DateTime DateCreated { get; set; }

    public string? UpdatedBy { get; set; }

    public DateTime? DateUpdated { get; set; }

    public ICollection<LookupItemEntity> Items { get; set; } = new List<LookupItemEntity>();
}
public sealed class LookupItemEntity
{
    public int RId { get; set; }

    public int FamilyId { get; set; }

    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    public bool IsActive { get; set; } = true;

    public string? CreatedBy { get; set; }

    public DateTime DateCreated { get; set; }

    public string? UpdatedBy { get; set; }

    public DateTime? DateUpdated { get; set; }

    public LookupFamilyEntity? Family { get; set; }
}