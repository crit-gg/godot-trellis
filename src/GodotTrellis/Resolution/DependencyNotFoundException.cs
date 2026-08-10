namespace GodotTrellis;

/// <summary>
/// Thrown when a required dependency cannot be resolved.
/// </summary>
public sealed class DependencyNotFoundException : InvalidOperationException
{
    /// <summary>
    /// The type of the node that attempted to resolve the dependency.
    /// </summary>
    public Type OwnerType { get; }

    /// <summary>
    /// The dependency type that could not be found.
    /// </summary>
    public Type DependencyType { get; }

    /// <summary>
    /// The resolution strategy that was used.
    /// </summary>
    public ResolveStrategy Strategy { get; }

    /// <summary>
    /// Creates an exception describing a failed resolution.
    /// </summary>
    /// <param name="ownerType">The node type that attempted the resolution.</param>
    /// <param name="dependencyType">The dependency type that could not be found.</param>
    /// <param name="strategy">The resolution strategy that was used.</param>
    public DependencyNotFoundException(
        Type ownerType,
        Type dependencyType,
        ResolveStrategy strategy)
        : base($"{ownerType.Name} could not resolve {dependencyType.Name} " +
               $"using strategy {strategy}. No matching provider found in the scene tree.")
    {
        OwnerType = ownerType;
        DependencyType = dependencyType;
        Strategy = strategy;
    }
}