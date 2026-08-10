namespace GodotTrellis.Generator;

/// <summary>What kind of member the implementation is emitted for.</summary>
internal enum MemberKind
{
    Property,
    Method,
}

/// <summary>
/// Represents the extracted data from a single [From*] attributed partial
/// property or partial method.
/// </summary>
internal sealed class MemberModel
{
    /// <summary>Whether the implementation is a property or a method.</summary>
    public MemberKind Kind { get; }

    /// <summary>The property or method name.</summary>
    public string MemberName { get; }

    /// <summary>
    /// The fully qualified property type or method return type, including
    /// nullable reference type annotations. This is what the implementing
    /// partial declaration must repeat verbatim, any difference produces
    /// CS9256 for properties or CS8826 for methods.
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
    /// For collection members (IEnumerable&lt;T&gt;), the inner type name.
    /// Null for single-value members.
    /// </summary>
    public string? CollectionElementTypeName { get; }

    /// <summary>Whether this is a collection (IEnumerable&lt;T&gt;) member.</summary>
    public bool IsCollection => CollectionElementTypeName is not null;

    /// <summary>
    /// Whether the dependency is optional, derived from whether the type is
    /// nullable. Optional members resolve to <c>null</c> when no provider is
    /// found; required (non-nullable) ones throw.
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
    /// (for example <c>public override</c>). Both parts of a partial member
    /// must carry the same <c>virtual</c>/<c>override</c>/<c>sealed</c>/<c>new</c>
    /// combination or the compiler reports CS8800.
    /// </summary>
    public string Modifiers { get; }

    /// <summary>
    /// For methods that declare the optional <c>bool</c> parameter, its name
    /// (already escaped). The generated body forwards it as
    /// <c>forceRefresh</c>. Null for properties and for parameterless methods.
    /// <para>
    /// The name has to match the defining declaration exactly, a different one
    /// is a signature difference (CS8826). Any default value must be left off
    /// the implementing declaration (CS1066).
    /// </para>
    /// </summary>
    public string? RefreshParameterName { get; }

    public MemberModel(
        MemberKind kind,
        string memberName,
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
        string modifiers,
        string? refreshParameterName)
    {
        Kind = kind;
        MemberName = memberName;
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
        RefreshParameterName = refreshParameterName;
    }
}
