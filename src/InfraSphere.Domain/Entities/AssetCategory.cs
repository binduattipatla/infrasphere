using InfraSphere.Domain.Common;
using InfraSphere.Domain.Enums;

namespace InfraSphere.Domain.Entities;

/// <summary>
/// A node in the asset classification tree, e.g. HVAC → Chiller → Centrifugal.
/// </summary>
/// <remarks>
/// Categories are estate-wide, not per site: a chiller is a chiller wherever it is
/// installed, and planned maintenance is defined against the category.
/// <para>
/// The tree is stored twice on purpose. <see cref="ParentCategoryId"/> is the truth and
/// is what a foreign key can enforce; <see cref="Path"/> is derived from it and exists so
/// "everything under HVAC" is a prefix match on an index rather than a recursive query.
/// </para>
/// </remarks>
public class AssetCategory : AuditableEntity
{
    /// <summary>Separates the codes in <see cref="Path"/>. Not permitted inside a code.</summary>
    public const char PathSeparator = '/';

    public Guid Id { get; set; }

    public Guid? ParentCategoryId { get; set; }

    public AssetCategory? Parent { get; set; }

    /// <summary>Short, stable identifier, unique across the estate (e.g. "CHILLER").</summary>
    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    /// <summary>Codes from the root down to this node, joined by '/': "HVAC/CHILLER/CENTRIFUGAL".</summary>
    public string Path { get; set; } = string.Empty;

    /// <summary>Zero for a root category.</summary>
    public int Depth { get; set; }

    /// <summary>Criticality suggested for a new asset in this category. The asset's own value wins.</summary>
    public AssetCriticality? DefaultCriticality { get; set; }

    /// <summary>Typical service life, used to project replacement dates.</summary>
    public int? ExpectedLifeMonths { get; set; }

    /// <summary>Inactive categories stay on existing assets but are not offered for new ones.</summary>
    public bool IsActive { get; set; } = true;

    public ICollection<AssetCategory> Children { get; set; } = new List<AssetCategory>();

    public ICollection<Asset> Assets { get; set; } = new List<Asset>();

    /// <summary>
    /// Builds the path for a node with this code under <paramref name="parent"/>, so the
    /// rule for composing one lives in a single place.
    /// </summary>
    public static string BuildPath(AssetCategory? parent, string code) =>
        parent is null ? code : $"{parent.Path}{PathSeparator}{code}";
}
