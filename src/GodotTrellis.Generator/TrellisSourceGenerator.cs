using System.Collections.Immutable;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GodotTrellis.Generator;

[Generator(LanguageNames.CSharp)]
public sealed class TrellisSourceGenerator : IIncrementalGenerator
{
    private const string FromAncestorAttributeMetadataName = "GodotTrellis.FromAncestorAttribute";
    private const string FromOwnerAttributeMetadataName = "GodotTrellis.FromOwnerAttribute";
    private const string FromGroupAttributeMetadataName = "GodotTrellis.FromGroupAttribute";
    private const string FromChildAttributeMetadataName = "GodotTrellis.FromChildAttribute";
    private const string FromSiblingAttributeMetadataName = "GodotTrellis.FromSiblingAttribute";
    private const string GodotNodeMetadataName = "Godot.Node";

    /// <summary>
    /// Fully qualified display format that keeps nullable reference type
    /// annotations. <see cref="SymbolDisplayFormat.FullyQualifiedFormat"/>
    /// drops them, which makes the generated partial declaration differ from
    /// the user's and produces CS9256.
    /// </summary>
    private static readonly SymbolDisplayFormat DeclaredTypeFormat =
        SymbolDisplayFormat.FullyQualifiedFormat.AddMiscellaneousOptions(
            SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var fromAncestorProperties = CreateAttributedPropertyProvider(
            context, FromAncestorAttributeMetadataName);
        var fromOwnerProperties = CreateAttributedPropertyProvider(
            context, FromOwnerAttributeMetadataName);
        var fromGroupProperties = CreateAttributedPropertyProvider(
            context, FromGroupAttributeMetadataName);
        var fromChildProperties = CreateAttributedPropertyProvider(
            context, FromChildAttributeMetadataName);
        var fromSiblingProperties = CreateAttributedPropertyProvider(
            context, FromSiblingAttributeMetadataName);

        var candidateProperties = fromAncestorProperties
            .Collect()
            .Combine(fromOwnerProperties.Collect())
            .Combine(fromGroupProperties.Collect())
            .Combine(fromChildProperties.Collect())
            .Combine(fromSiblingProperties.Collect())
            .Select(static (x, _) => MergePropertySymbols(
                x.Left.Left.Left.Left,
                x.Left.Left.Left.Right,
                x.Left.Left.Right,
                x.Left.Right,
                x.Right));

        var symbols = context.CompilationProvider
            .Select(static (compilation, _) => SymbolLookup.Create(compilation));

        var propertyInfos = candidateProperties
            .Combine(symbols)
            .Select(static (x, ct) => BuildPropertyInfos(
                x.Left,
                x.Right,
                ct));

        context.RegisterSourceOutput(propertyInfos, static (spc, properties) =>
        {
            // Report all diagnostics first.
            foreach (var prop in properties)
            {
                if (prop.Diagnostics is not null)
                {
                    foreach (var diag in prop.Diagnostics)
                        spc.ReportDiagnostic(diag);
                }
            }

            // Group valid properties by class and emit source.
            var groups = properties
                .Where(p => !p.HasErrors)
                .GroupBy(p => p.TypeKey, StringComparer.Ordinal);

            foreach (var group in groups)
            {
                var first = group.First();
                var propModels = group.Select(p => p.Property).ToList();

                var model = new ClassModel(
                    first.TypeDeclaration,
                    first.ContainingTypeDeclarations,
                    first.Namespace,
                    first.EmitResolver,
                    propModels);

                var source = Emitter.Emit(model);

                spc.AddSource($"{ToHintName(first.TypeKey)}.g.cs", source);
            }
        });
    }

    private static IncrementalValuesProvider<IPropertySymbol> CreateAttributedPropertyProvider(
        IncrementalGeneratorInitializationContext context,
        string attributeMetadataName)
    {
        return context.SyntaxProvider.ForAttributeWithMetadataName(
            fullyQualifiedMetadataName: attributeMetadataName,
            predicate: static (node, _) => node is PropertyDeclarationSyntax,
            transform: static (ctx, _) => (IPropertySymbol)ctx.TargetSymbol);
    }

    private static ImmutableArray<IPropertySymbol> MergePropertySymbols(
        ImmutableArray<IPropertySymbol> fromAncestorProperties,
        ImmutableArray<IPropertySymbol> fromOwnerProperties,
        ImmutableArray<IPropertySymbol> fromGroupProperties,
        ImmutableArray<IPropertySymbol> fromChildProperties,
        ImmutableArray<IPropertySymbol> fromSiblingProperties)
    {
        var builder = ImmutableArray.CreateBuilder<IPropertySymbol>(
            fromAncestorProperties.Length +
            fromOwnerProperties.Length +
            fromGroupProperties.Length +
            fromChildProperties.Length +
            fromSiblingProperties.Length);

        builder.AddRange(fromAncestorProperties);
        builder.AddRange(fromOwnerProperties);
        builder.AddRange(fromGroupProperties);
        builder.AddRange(fromChildProperties);
        builder.AddRange(fromSiblingProperties);

        return builder.ToImmutable();
    }

    private static ImmutableArray<PropertyInfo> BuildPropertyInfos(
        ImmutableArray<IPropertySymbol> propertySymbols,
        SymbolLookup symbols,
        CancellationToken ct)
    {
        var seen = new HashSet<IPropertySymbol>(SymbolEqualityComparer.Default);
        var builder = ImmutableArray.CreateBuilder<PropertyInfo>();

        foreach (var propSymbol in propertySymbols)
        {
            ct.ThrowIfCancellationRequested();

            if (!seen.Add(propSymbol))
                continue;

            var info = ExtractPropertyInfo(propSymbol, symbols, ct);
            if (info is not null)
                builder.Add(info);
        }

        return builder.ToImmutable();
    }

    /// <summary>
    /// Semantic analysis of a candidate property.
    /// </summary>
    private static PropertyInfo? ExtractPropertyInfo(
        IPropertySymbol propSymbol,
        SymbolLookup symbols,
        CancellationToken ct)
    {
        var declarations = GetPropertyDeclarations(propSymbol, ct);
        var location = declarations.Count > 0
            ? declarations[0].GetLocation()
            : propSymbol.Locations.FirstOrDefault();

        if (location is null)
            return null;

        // Find From* attributes.
        var fromAttributes = new List<(AttributeData attr, ResolveStrategyModel strategy)>();

        foreach (var attrData in propSymbol.GetAttributes())
        {
            if (TryGetStrategy(attrData.AttributeClass, symbols, out var strategy))
                fromAttributes.Add((attrData, strategy));
        }

        if (fromAttributes.Count == 0)
            return null;

        List<Diagnostic>? diagnostics = null;
        var hasErrors = false;

        // GTR005: Multiple From* attributes.
        if (fromAttributes.Count > 1)
        {
            diagnostics ??= new List<Diagnostic>();
            diagnostics.Add(Diagnostic.Create(
                DiagnosticDescriptors.MultipleFromAttributes,
                location,
                propSymbol.Name));
            hasErrors = true;
        }

        var (primaryAttr, primaryStrategy) = fromAttributes[0];

        // GTR001: Property must be partial.
        if (!IsPartialProperty(declarations))
        {
            diagnostics ??= new List<Diagnostic>();
            diagnostics.Add(Diagnostic.Create(
                DiagnosticDescriptors.NonPartialProperty,
                location,
                propSymbol.Name));
            hasErrors = true;
        }

        // GTR002: Containing class must inherit from Godot.Node.
        var containingType = propSymbol.ContainingType;
        if (!InheritsFromGodotNode(containingType, symbols.GodotNode))
        {
            diagnostics ??= new List<Diagnostic>();
            diagnostics.Add(Diagnostic.Create(
                DiagnosticDescriptors.NotANodeClass,
                location,
                propSymbol.Name,
                containingType.Name));
            hasErrors = true;
        }

        // Extract attribute parameters.
        var groupName = GetConstructorArgString(primaryAttr, 0);
        var deep = GetNamedArgBool(primaryAttr, "Deep") ?? false;
        var useSceneFilePath = GetNamedArgBool(primaryAttr, "UseSceneFilePath") ?? false;
        var disableCache = GetNamedArgBool(primaryAttr, "DisableCache") ?? false;
        var transient = GetNamedArgBool(primaryAttr, "Transient") ?? false;

        // GTR003: FromGroup must have a group name.
        if (primaryStrategy == ResolveStrategyModel.Group && string.IsNullOrEmpty(groupName))
        {
            diagnostics ??= new List<Diagnostic>();
            diagnostics.Add(Diagnostic.Create(
                DiagnosticDescriptors.MissingGroupName,
                location,
                propSymbol.Name));
            hasErrors = true;
        }

        // GTR006: every enclosing type must be partial too, otherwise the
        // generated nesting collides with the user's declaration (CS0260).
        foreach (var enclosing in EnumerateContainingTypes(containingType))
        {
            if (IsPartialType(enclosing))
                continue;

            diagnostics ??= new List<Diagnostic>();
            diagnostics.Add(Diagnostic.Create(
                DiagnosticDescriptors.NonPartialContainingType,
                location,
                enclosing.Name,
                propSymbol.Name));
            hasErrors = true;
        }

        // Type analysis. Nullability is the source of truth for optionality:
        // a nullable property type resolves to null when no provider is found,
        // a non-nullable type throws.
        var propertyType = propSymbol.Type;
        var isOptional = propertyType.NullableAnnotation == NullableAnnotation.Annotated;

        // The declared type is repeated verbatim, annotations included, so the
        // implementing declaration matches the defining one (CS9256/CS8603).
        var typeName = propertyType.ToDisplayString(DeclaredTypeFormat);

        // Resolve<T>/ResolveOptional<T> are constrained to `where T : class`,
        // so the type argument must never carry the nullable annotation.
        var resolveTypeName = NonNullableDisplayString(propertyType);

        // Detect IEnumerable<T> / IReadOnlyList<T>.
        string? collectionElementTypeName = null;
        if (IsCollectionType(propertyType, out var elementType))
            collectionElementTypeName = NonNullableDisplayString(elementType!);

        // Containing class info.
        var ns = containingType.ContainingNamespace?.IsGlobalNamespace == true
            ? null
            : containingType.ContainingNamespace?.ToDisplayString();

        var propModel = new PropertyModel(
            propertyName: propSymbol.Name,
            typeName: typeName,
            resolveTypeName: resolveTypeName,
            collectionElementTypeName: collectionElementTypeName,
            isOptional: isOptional,
            strategy: primaryStrategy,
            groupName: groupName,
            deep: deep,
            useSceneFilePath: useSceneFilePath,
            disableCache: disableCache,
            transient: transient,
            modifiers: BuildPropertyModifiers(declarations, propSymbol));

        return new PropertyInfo(
            typeKey: containingType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            typeDeclaration: BuildTypeDeclaration(containingType),
            containingTypeDeclarations: BuildContainingTypeDeclarations(containingType),
            ns: ns,
            emitResolver: !HasInheritedResolver(containingType, symbols),
            property: propModel,
            diagnostics: diagnostics,
            hasErrors: hasErrors);
    }

    private static string NonNullableDisplayString(ITypeSymbol type)
    {
        return type
            .WithNullableAnnotation(NullableAnnotation.NotAnnotated)
            .ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
    }

    /// <summary>
    /// Copies the modifiers the user wrote (minus <c>partial</c>) onto the
    /// implementing declaration. Both parts must carry the same
    /// <c>virtual</c>/<c>override</c>/<c>sealed</c>/<c>new</c> combination
    /// (CS8800), and <c>new</c> is what silences CS0108 when the property
    /// intentionally hides a base member.
    /// </summary>
    private static string BuildPropertyModifiers(
        List<PropertyDeclarationSyntax> declarations,
        IPropertySymbol propSymbol)
    {
        if (declarations.Count == 0)
            return AccessibilityToString(propSymbol.DeclaredAccessibility);

        var modifiers = new List<string>();

        foreach (var modifier in declarations[0].Modifiers)
        {
            if (!modifier.IsKind(SyntaxKind.PartialKeyword))
                modifiers.Add(modifier.ValueText);
        }

        return modifiers.Count == 0
            ? AccessibilityToString(propSymbol.DeclaredAccessibility)
            : string.Join(" ", modifiers);
    }

    /// <summary>
    /// Whether a base class already exposes a <c>GDTrellis</c> member visible
    /// from <paramref name="type"/>, either because it was compiled with this
    /// generator or because it is another source class in this compilation
    /// that will get one. Redeclaring it would hide the inherited member
    /// (CS0108) and give the hierarchy two independent caches.
    /// </summary>
    private static bool HasInheritedResolver(INamedTypeSymbol type, SymbolLookup symbols)
    {
        for (var baseType = type.BaseType; baseType is not null; baseType = baseType.BaseType)
        {
            var definition = baseType.OriginalDefinition;

            foreach (var member in definition.GetMembers(Emitter.ResolverPropertyName))
            {
                if (symbols.Compilation.IsSymbolAccessibleWithin(member, type))
                    return true;
            }

            if (definition.DeclaringSyntaxReferences.Length > 0 &&
                DeclaresTrellisProperty(definition, symbols))
            {
                return true;
            }
        }

        return false;
    }

    private static bool DeclaresTrellisProperty(INamedTypeSymbol type, SymbolLookup symbols)
    {
        foreach (var member in type.GetMembers())
        {
            if (member is not IPropertySymbol property)
                continue;

            foreach (var attrData in property.GetAttributes())
            {
                if (TryGetStrategy(attrData.AttributeClass, symbols, out _))
                    return true;
            }
        }

        return false;
    }

    private static string BuildTypeDeclaration(INamedTypeSymbol type)
    {
        var accessibility = AccessibilityToString(type.DeclaredAccessibility);
        return $"{accessibility} partial {TypeKeyword(type)} {NameWithTypeParameters(type)}";
    }

    private static List<string> BuildContainingTypeDeclarations(INamedTypeSymbol type)
    {
        var declarations = new List<string>();

        foreach (var enclosing in EnumerateContainingTypes(type))
            declarations.Insert(0, BuildTypeDeclaration(enclosing));

        return declarations;
    }

    /// <summary>Enumerates enclosing types innermost first.</summary>
    private static IEnumerable<INamedTypeSymbol> EnumerateContainingTypes(INamedTypeSymbol type)
    {
        for (var enclosing = type.ContainingType; enclosing is not null; enclosing = enclosing.ContainingType)
            yield return enclosing;
    }

    private static bool IsPartialType(INamedTypeSymbol type)
    {
        foreach (var syntaxRef in type.DeclaringSyntaxReferences)
        {
            if (syntaxRef.GetSyntax() is TypeDeclarationSyntax declaration &&
                declaration.Modifiers.Any(SyntaxKind.PartialKeyword))
            {
                return true;
            }
        }

        return false;
    }

    private static string TypeKeyword(INamedTypeSymbol type)
    {
        return type.TypeKind switch
        {
            TypeKind.Struct => type.IsRecord ? "record struct" : "struct",
            TypeKind.Interface => "interface",
            _ => type.IsRecord ? "record" : "class",
        };
    }

    private static string NameWithTypeParameters(INamedTypeSymbol type)
    {
        var name = Emitter.EscapeIdentifier(type.Name);

        if (type.TypeParameters.Length == 0)
            return name;

        var typeParameters = type.TypeParameters.Select(p => Emitter.EscapeIdentifier(p.Name));
        return $"{name}<{string.Join(", ", typeParameters)}>";
    }

    /// <summary>
    /// Turns a fully qualified type name into a stable, filesystem-safe hint name.
    /// </summary>
    private static string ToHintName(string typeKey)
    {
        var name = typeKey.StartsWith("global::", StringComparison.Ordinal)
            ? typeKey.Substring("global::".Length)
            : typeKey;

        var builder = new StringBuilder(name.Length);

        foreach (var c in name)
            builder.Append(char.IsLetterOrDigit(c) || c == '.' || c == '_' ? c : '_');

        return builder.ToString();
    }

    private static List<PropertyDeclarationSyntax> GetPropertyDeclarations(
        IPropertySymbol propertySymbol,
        CancellationToken ct)
    {
        var declarations = new List<PropertyDeclarationSyntax>(
            propertySymbol.DeclaringSyntaxReferences.Length);

        foreach (var syntaxRef in propertySymbol.DeclaringSyntaxReferences)
        {
            ct.ThrowIfCancellationRequested();

            if (syntaxRef.GetSyntax(ct) is PropertyDeclarationSyntax declaration)
                declarations.Add(declaration);
        }

        return declarations;
    }

    private static bool IsPartialProperty(List<PropertyDeclarationSyntax> declarations)
    {
        foreach (var declaration in declarations)
        {
            if (declaration.Modifiers.Any(SyntaxKind.PartialKeyword))
                return true;
        }

        return false;
    }

    private static bool TryGetStrategy(
        INamedTypeSymbol? attributeClass,
        SymbolLookup symbols,
        out ResolveStrategyModel strategy)
    {
        if (attributeClass is null)
        {
            strategy = default;
            return false;
        }

        if (symbols.FromAncestorAttribute is not null &&
            SymbolEqualityComparer.Default.Equals(attributeClass, symbols.FromAncestorAttribute))
        {
            strategy = ResolveStrategyModel.Ancestor;
            return true;
        }

        if (symbols.FromOwnerAttribute is not null &&
            SymbolEqualityComparer.Default.Equals(attributeClass, symbols.FromOwnerAttribute))
        {
            strategy = ResolveStrategyModel.Owner;
            return true;
        }

        if (symbols.FromGroupAttribute is not null &&
            SymbolEqualityComparer.Default.Equals(attributeClass, symbols.FromGroupAttribute))
        {
            strategy = ResolveStrategyModel.Group;
            return true;
        }

        if (symbols.FromChildAttribute is not null &&
            SymbolEqualityComparer.Default.Equals(attributeClass, symbols.FromChildAttribute))
        {
            strategy = ResolveStrategyModel.Child;
            return true;
        }

        if (symbols.FromSiblingAttribute is not null &&
            SymbolEqualityComparer.Default.Equals(attributeClass, symbols.FromSiblingAttribute))
        {
            strategy = ResolveStrategyModel.Sibling;
            return true;
        }

        strategy = default;
        return false;
    }

    private static bool InheritsFromGodotNode(
        INamedTypeSymbol? type,
        INamedTypeSymbol? godotNodeType)
    {
        if (godotNodeType is null)
            return false;

        while (type is not null)
        {
            if (SymbolEqualityComparer.Default.Equals(type, godotNodeType))
                return true;
            type = type.BaseType;
        }

        return false;
    }

    private static bool IsCollectionType(ITypeSymbol type, out ITypeSymbol? elementType)
    {
        elementType = null;

        if (type is INamedTypeSymbol namedType &&
            namedType.IsGenericType &&
            namedType.TypeArguments.Length == 1)
        {
            var originalDef = namedType.OriginalDefinition;
            var ns = originalDef.ContainingNamespace?.ToDisplayString();

            if (ns == "System.Collections.Generic" &&
                (originalDef.Name == "IEnumerable" || originalDef.Name == "IReadOnlyList"))
            {
                elementType = namedType.TypeArguments[0];
                return true;
            }
        }

        return false;
    }

    private static bool? GetNamedArgBool(AttributeData attr, string name)
    {
        foreach (var namedArg in attr.NamedArguments)
        {
            if (namedArg.Key == name && namedArg.Value.Value is bool boolValue)
                return boolValue;
        }
        return null;
    }

    private static string? GetConstructorArgString(AttributeData attr, int index)
    {
        if (attr.ConstructorArguments.Length > index &&
            attr.ConstructorArguments[index].Value is string strValue)
            return strValue;

        return null;
    }

    private static string AccessibilityToString(Accessibility accessibility)
    {
        return accessibility switch
        {
            Accessibility.Public => "public",
            Accessibility.Internal => "internal",
            Accessibility.Protected => "protected",
            Accessibility.Private => "private",
            Accessibility.ProtectedOrInternal => "protected internal",
            Accessibility.ProtectedAndInternal => "private protected",
            _ => "internal",
        };
    }

    /// <summary>
    /// Intermediate data carrier for a single property between extraction and grouping.
    /// </summary>
    internal sealed class PropertyInfo
    {
        /// <summary>Fully qualified name of the containing type, used to group properties.</summary>
        public string TypeKey { get; }

        public string TypeDeclaration { get; }
        public List<string> ContainingTypeDeclarations { get; }
        public string? Namespace { get; }
        public bool EmitResolver { get; }
        public PropertyModel Property { get; }
        public List<Diagnostic>? Diagnostics { get; }
        public bool HasErrors { get; }

        public PropertyInfo(
            string typeKey,
            string typeDeclaration,
            List<string> containingTypeDeclarations,
            string? ns,
            bool emitResolver,
            PropertyModel property,
            List<Diagnostic>? diagnostics,
            bool hasErrors)
        {
            TypeKey = typeKey;
            TypeDeclaration = typeDeclaration;
            ContainingTypeDeclarations = containingTypeDeclarations;
            Namespace = ns;
            EmitResolver = emitResolver;
            Property = property;
            Diagnostics = diagnostics;
            HasErrors = hasErrors;
        }
    }

    private readonly struct SymbolLookup
    {
        public Compilation Compilation { get; }
        public INamedTypeSymbol? FromAncestorAttribute { get; }
        public INamedTypeSymbol? FromOwnerAttribute { get; }
        public INamedTypeSymbol? FromGroupAttribute { get; }
        public INamedTypeSymbol? FromChildAttribute { get; }
        public INamedTypeSymbol? FromSiblingAttribute { get; }
        public INamedTypeSymbol? GodotNode { get; }

        public SymbolLookup(
            Compilation compilation,
            INamedTypeSymbol? fromAncestorAttribute,
            INamedTypeSymbol? fromOwnerAttribute,
            INamedTypeSymbol? fromGroupAttribute,
            INamedTypeSymbol? fromChildAttribute,
            INamedTypeSymbol? fromSiblingAttribute,
            INamedTypeSymbol? godotNode)
        {
            Compilation = compilation;
            FromAncestorAttribute = fromAncestorAttribute;
            FromOwnerAttribute = fromOwnerAttribute;
            FromGroupAttribute = fromGroupAttribute;
            FromChildAttribute = fromChildAttribute;
            FromSiblingAttribute = fromSiblingAttribute;
            GodotNode = godotNode;
        }

        public static SymbolLookup Create(Compilation compilation)
        {
            return new SymbolLookup(
                compilation,
                compilation.GetTypeByMetadataName(FromAncestorAttributeMetadataName),
                compilation.GetTypeByMetadataName(FromOwnerAttributeMetadataName),
                compilation.GetTypeByMetadataName(FromGroupAttributeMetadataName),
                compilation.GetTypeByMetadataName(FromChildAttributeMetadataName),
                compilation.GetTypeByMetadataName(FromSiblingAttributeMetadataName),
                compilation.GetTypeByMetadataName(GodotNodeMetadataName));
        }
    }
}
