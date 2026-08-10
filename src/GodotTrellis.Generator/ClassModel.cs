namespace GodotTrellis.Generator;

/// <summary>
/// Represents the containing class for a set of attributed properties.
/// </summary>
internal sealed class ClassModel
{
    /// <summary>
    /// The declaration header for the class the properties live on, for
    /// example <c>public partial class Spawner</c>.
    /// </summary>
    public string TypeDeclaration { get; }

    /// <summary>
    /// Declaration headers for the enclosing types, outermost first. Empty for
    /// a top-level type.
    /// </summary>
    public IReadOnlyList<string> ContainingTypeDeclarations { get; }

    /// <summary>The namespace, or null if in global namespace.</summary>
    public string? Namespace { get; }

    /// <summary>
    /// Whether to emit the <c>GDTrellis</c> resolver. False when a base class
    /// already exposes an accessible one, in which case redeclaring it would
    /// hide the inherited member (CS0108) and split the resolution cache in two.
    /// </summary>
    public bool EmitResolver { get; }

    /// <summary>All attributed properties on this class.</summary>
    public List<PropertyModel> Properties { get; }

    public ClassModel(
        string typeDeclaration,
        IReadOnlyList<string> containingTypeDeclarations,
        string? ns,
        bool emitResolver,
        List<PropertyModel> properties)
    {
        TypeDeclaration = typeDeclaration;
        ContainingTypeDeclarations = containingTypeDeclarations;
        Namespace = ns;
        EmitResolver = emitResolver;
        Properties = properties;
    }
}
