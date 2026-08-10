namespace GodotTrellis.Generator;

/// <summary>
/// Represents the extracted data from a single [From*] attributed partial property.
/// </summary>
internal sealed class PropertyModel
{
    /// <summary>The property name.</summary>
    public string PropertyName { get; }

    /// <summary>
    /// The fully qualified type name of the property, including nullable
    /// reference type annotations. This is what the implementing partial
    /// declaration must repeat verbatim, any difference produces CS9256.
    /// </summary>
    public string TypeName { get; }

    /// <summary>
    /// The fully qualified type name with the outer nullable annotation
    /// removed, used as the type argument to <c>Resolve</c> /
    /// <c>ResolveOptional</c> so it satisfies their <c>where T : class</c>
    /// constraint.
    /// </summary>
    public string ResolveTypeName { get; }

    /// <summary>
    /// For collection properties (IEnumerable&lt;T&gt;), the inner type name.
    /// Null for single-value properties.
    /// </summary>
    public string? CollectionElementTypeName { get; }

    /// <summary>Whether this is a collection (IEnumerable&lt;T&gt;) property.</summary>
    public bool IsCollection => CollectionElementTypeName is not null;

    /// <summary>
    /// Whether the property is optional, derived from whether the property
    /// type is nullable. Optional properties resolve to <c>null</c> when no
    /// provider is found; required (non-nullable) properties throw.
    /// </summary>
    public bool IsOptional { get; }

    /// <summary>The resolution strategy.</summary>
    public ResolveStrategyModel Strategy { get; }

    /// <summary>For FromGroup: the group name. Null otherwise.</summary>
    public string? GroupName { get; }

    /// <summary>For FromChild: whether deep search is enabled.</summary>
    public bool Deep { get; }

    /// <summary>For FromOwner: whether to use SceneFilePath.</summary>
    public bool UseSceneFilePath { get; }

    /// <summary>Whether caching is disabled, re-resolves on every access.</summary>
    public bool DisableCache { get; }

    /// <summary>
    /// Whether the dependency is transient: cached, but re-resolved when the
    /// cached provider or value has been freed.
    /// </summary>
    public bool Transient { get; }

    /// <summary>
    /// The modifiers written on the defining declaration, minus <c>partial</c>
    /// (for example <c>public override</c>). Both parts of a partial property
    /// must carry the same <c>virtual</c>/<c>override</c>/<c>sealed</c>/<c>new</c>
    /// combination or the compiler reports CS8800.
    /// </summary>
    public string Modifiers { get; }

    public PropertyModel(
        string propertyName,
        string typeName,
        string resolveTypeName,
        string? collectionElementTypeName,
        bool isOptional,
        ResolveStrategyModel strategy,
        string? groupName,
        bool deep,
        bool useSceneFilePath,
        bool disableCache,
        bool transient,
        string modifiers)
    {
        PropertyName = propertyName;
        TypeName = typeName;
        ResolveTypeName = resolveTypeName;
        CollectionElementTypeName = collectionElementTypeName;
        IsOptional = isOptional;
        Strategy = strategy;
        GroupName = groupName;
        Deep = deep;
        UseSceneFilePath = useSceneFilePath;
        DisableCache = disableCache;
        Transient = transient;
        Modifiers = modifiers;
    }
}
