namespace GodotTrellis;

/// <summary>
/// Base class for all GodotTrellis resolution attributes.
/// Cannot be used directly, use one of the derived attributes:
/// <see cref="FromAncestorAttribute"/>, <see cref="FromOwnerAttribute"/>,
/// <see cref="FromGroupAttribute"/>, <see cref="FromChildAttribute"/>, or
/// <see cref="FromSiblingAttribute"/>.
/// <para>
/// Can be applied to a partial property or to a partial method. A method must
/// be non-generic, return the dependency type, and declare either no
/// parameters or a single <c>bool</c> parameter. That parameter forces a fresh
/// tree walk when <c>true</c>, bypassing (and then refreshing) the cache.
/// </para>
/// <para>
/// Whether a dependency is required or optional is determined by the
/// nullability of the property type or method return type. A non-nullable type
/// (e.g. <c>ILogger</c>) is required and throws
/// <see cref="DependencyNotFoundException"/> when no provider is found; a
/// nullable type (e.g. <c>ILogger?</c>) is optional and returns <c>null</c>
/// instead.
/// </para>
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Method)]
public abstract class FromAttribute : Attribute
{
    /// <summary>
    /// If <c>true</c>, the resolved value is never cached, the dependency is
    /// re-resolved on every access. Defaults to <c>false</c>.
    /// <para>
    /// Takes precedence over <see cref="Transient"/> when both are set.
    /// </para>
    /// </summary>
    public bool DisableCache { get; set; }

    /// <summary>
    /// If <c>true</c>, the resolved value is cached as usual, but each access
    /// validates the cached provider and value with
    /// <see cref="Godot.GodotObject.IsInstanceValid(Godot.GodotObject)"/>. If a
    /// cached provider or value has been freed, the cache entry is invalidated
    /// and the dependency is re-resolved. Defaults to <c>false</c>.
    /// <para>
    /// Ignored when <see cref="DisableCache"/> is <c>true</c>.
    /// </para>
    /// </summary>
    public bool Transient { get; set; }
}
