using Microsoft.CodeAnalysis;

namespace GodotTrellis.Generator;

internal static class DiagnosticDescriptors
{
    private const string Category = "GodotTrellis";

    /// <summary>
    /// GTR001: [From*] attribute on a non-partial property or method.
    /// </summary>
    public static readonly DiagnosticDescriptor NonPartialMember = new(
        id: "GTR001",
        title: "Member must be partial",
        messageFormat: "Member '{0}' has a [From*] attribute but is not declared as partial",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Properties and methods using GodotTrellis resolution attributes must be declared as partial so the source generator can emit the implementation.");

    /// <summary>
    /// GTR002: [From*] attribute on a member in a class that doesn't inherit from Godot.Node.
    /// </summary>
    public static readonly DiagnosticDescriptor NotANodeClass = new(
        id: "GTR002",
        title: "Containing class must inherit from Godot.Node",
        messageFormat: "Member '{0}' has a [From*] attribute but its containing class '{1}' does not inherit from Godot.Node",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "GodotTrellis resolution attributes can only be used in classes that inherit from Godot.Node, as the resolver requires scene tree access.");

    /// <summary>
    /// GTR003: [FromGroup] used without a group name parameter.
    /// </summary>
    public static readonly DiagnosticDescriptor MissingGroupName = new(
        id: "GTR003",
        title: "FromGroup requires a group name",
        messageFormat: "Member '{0}' uses [FromGroup] without specifying a group name",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "The [FromGroup] attribute requires a group name as a constructor argument, e.g. [FromGroup(\"services\")].");

    // GTR004 (OptionalButNotNullable) was retired: optionality is now derived
    // directly from the property's nullability, so the mismatch it guarded
    // against can no longer occur. The id is left unused to avoid renumbering.

    /// <summary>
    /// GTR005: Multiple [From*] attributes on the same member.
    /// </summary>
    public static readonly DiagnosticDescriptor MultipleFromAttributes = new(
        id: "GTR005",
        title: "Multiple resolution attributes on the same member",
        messageFormat: "Member '{0}' has multiple [From*] attributes; only one resolution strategy is allowed per member",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Each property or method should have exactly one resolution attribute. Generation is skipped for members with multiple [From*] attributes.");

    /// <summary>
    /// GTR006: [From*] member on a nested class whose enclosing type is not partial.
    /// </summary>
    public static readonly DiagnosticDescriptor NonPartialContainingType = new(
        id: "GTR006",
        title: "Enclosing type must be partial",
        messageFormat: "Type '{0}' must be declared as partial because it encloses the class declaring '{1}'",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "The generated implementation is emitted inside the same type nesting as the declaring class, so every enclosing type must also be declared as partial.");

    /// <summary>
    /// GTR007: [From*] method returns void.
    /// </summary>
    public static readonly DiagnosticDescriptor MethodReturnsVoid = new(
        id: "GTR007",
        title: "Resolution method must return the dependency",
        messageFormat: "Method '{0}' has a [From*] attribute but returns void; it must return the dependency type",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "A [From*] method is the resolution itself, so its return type names the dependency. Return a nullable type to make the dependency optional, or IEnumerable<T> to collect every match.");

    /// <summary>
    /// GTR008: [From*] method has an unsupported parameter list.
    /// </summary>
    public static readonly DiagnosticDescriptor InvalidMethodParameters = new(
        id: "GTR008",
        title: "Resolution method has unsupported parameters",
        messageFormat: "Method '{0}' has a [From*] attribute but its parameters are not supported; declare either no parameters or a single by-value bool parameter",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "A [From*] method takes at most one parameter: a bool that, when true, forces a fresh tree walk instead of reading the cache. Its name is up to you; ref, out, in and params are not supported.");

    /// <summary>
    /// GTR009: [From*] method declares type parameters.
    /// </summary>
    public static readonly DiagnosticDescriptor GenericMethod = new(
        id: "GTR009",
        title: "Resolution method cannot be generic",
        messageFormat: "Method '{0}' has a [From*] attribute but declares type parameters; the dependency type must be known at compile time",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "The generator emits a concrete resolver call, so the dependency type has to be a fixed type rather than a method type parameter.");
}
