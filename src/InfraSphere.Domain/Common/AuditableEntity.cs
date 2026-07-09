namespace InfraSphere.Domain.Common;

/// <summary>
/// Base type for entities that carry creation and modification stamps.
/// The stamps are maintained centrally by <c>InfraSphereDbContext.SaveChangesAsync</c>
/// so that no call site can forget to set them.
/// </summary>
public abstract class AuditableEntity
{
    public DateTime CreatedAtUtc { get; set; }

    public DateTime? UpdatedAtUtc { get; set; }
}
