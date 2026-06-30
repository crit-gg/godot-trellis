namespace GodotTrellis.Generator;

/// <summary>
/// Represents the extracted data from a single [From*] attributed partial property.
/// </summary>
internal sealed class PropertyModel
{
    /// <summary>The property name.</summary>
    public string PropertyName { get; }

    /// <summary>The fully qualified type name of the property.</summary>
    public string TypeName { get; }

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

    /// <summary>
    /// For optional properties, the non-nullable type name used for ResolveOptional&lt;T&gt;.
    /// Null for required properties.
    /// </summary>
    public string? OptionalResolveTypeName { get; }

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

    /// <summary> The access modifier (public, internal, etc.) of the property. </summary>
    public string AccessModifier { get; }

    public PropertyModel(
        string propertyName,
        string typeName,
        string? collectionElementTypeName,
        bool isOptional,
        string? optionalResolveTypeName,
        ResolveStrategyModel strategy,
        string? groupName,
        bool deep,
        bool useSceneFilePath,
        bool disableCache,
        bool transient,
        string accessModifier)
    {
        PropertyName = propertyName;
        TypeName = typeName;
        CollectionElementTypeName = collectionElementTypeName;
        IsOptional = isOptional;
        OptionalResolveTypeName = optionalResolveTypeName;
        Strategy = strategy;
        GroupName = groupName;
        Deep = deep;
        UseSceneFilePath = useSceneFilePath;
        DisableCache = disableCache;
        Transient = transient;
        AccessModifier = accessModifier;
    }
}
