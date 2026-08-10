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
        var fromAncestorMembers = CreateAttributedMemberProvider(
            context, FromAncestorAttributeMetadataName);
        var fromOwnerMembers = CreateAttributedMemberProvider(
            context, FromOwnerAttributeMetadataName);
        var fromGroupMembers = CreateAttributedMemberProvider(
            context, FromGroupAttributeMetadataName);
        var fromChildMembers = CreateAttributedMemberProvider(
            context, FromChildAttributeMetadataName);
        var fromSiblingMembers = CreateAttributedMemberProvider(
            context, FromSiblingAttributeMetadataName);

        var candidateMembers = fromAncestorMembers
            .Collect()
            .Combine(fromOwnerMembers.Collect())
            .Combine(fromGroupMembers.Collect())
            .Combine(fromChildMembers.Collect())
            .Combine(fromSiblingMembers.Collect())
            .Select(static (x, _) => MergeMemberSymbols(
                x.Left.Left.Left.Left,
                x.Left.Left.Left.Right,
                x.Left.Left.Right,
                x.Left.Right,
                x.Right));

        var symbols = context.CompilationProvider
            .Select(static (compilation, _) => SymbolLookup.Create(compilation));

        var memberInfos = candidateMembers
            .Combine(symbols)
            .Select(static (x, ct) => BuildMemberInfos(
                x.Left,
                x.Right,
                ct));

        context.RegisterSourceOutput(memberInfos, static (spc, members) =>
        {
            // Report all diagnostics first.
            foreach (var member in members)
            {
                if (member.Diagnostics is not null)
                {
                    foreach (var diag in member.Diagnostics)
                        spc.ReportDiagnostic(diag);
                }
            }

            // Group valid members by class and emit source.
            var groups = members
                .Where(m => !m.HasErrors)
                .GroupBy(m => m.TypeKey, StringComparer.Ordinal);

            foreach (var group in groups)
            {
                var first = group.First();
                var memberModels = group.Select(m => m.Member).ToList();

                var model = new ClassModel(
                    first.TypeDeclaration,
                    first.ContainingTypeDeclarations,
                    first.Namespace,
                    first.EmitResolver,
                    memberModels);

                var source = Emitter.Emit(model);

                spc.AddSource($"{ToHintName(first.TypeKey)}.g.cs", source);
            }
        });
    }

    private static IncrementalValuesProvider<ISymbol> CreateAttributedMemberProvider(
        IncrementalGeneratorInitializationContext context,
        string attributeMetadataName)
    {
        return context.SyntaxProvider.ForAttributeWithMetadataName(
            fullyQualifiedMetadataName: attributeMetadataName,
            predicate: static (node, _) => node is PropertyDeclarationSyntax or MethodDeclarationSyntax,
            transform: static (ctx, _) => ctx.TargetSymbol);
    }

    private static ImmutableArray<ISymbol> MergeMemberSymbols(
        ImmutableArray<ISymbol> fromAncestorMembers,
        ImmutableArray<ISymbol> fromOwnerMembers,
        ImmutableArray<ISymbol> fromGroupMembers,
        ImmutableArray<ISymbol> fromChildMembers,
        ImmutableArray<ISymbol> fromSiblingMembers)
    {
        var builder = ImmutableArray.CreateBuilder<ISymbol>(
            fromAncestorMembers.Length +
            fromOwnerMembers.Length +
            fromGroupMembers.Length +
            fromChildMembers.Length +
            fromSiblingMembers.Length);

        builder.AddRange(fromAncestorMembers);
        builder.AddRange(fromOwnerMembers);
        builder.AddRange(fromGroupMembers);
        builder.AddRange(fromChildMembers);
        builder.AddRange(fromSiblingMembers);

        return builder.ToImmutable();
    }

    private static ImmutableArray<MemberInfo> BuildMemberInfos(
        ImmutableArray<ISymbol> memberSymbols,
        SymbolLookup symbols,
        CancellationToken ct)
    {
        var seen = new HashSet<ISymbol>(SymbolEqualityComparer.Default);
        var builder = ImmutableArray.CreateBuilder<MemberInfo>();

        foreach (var memberSymbol in memberSymbols)
        {
            ct.ThrowIfCancellationRequested();

            if (!seen.Add(memberSymbol))
                continue;

            var info = ExtractMemberInfo(memberSymbol, symbols, ct);
            if (info is not null)
                builder.Add(info);
        }

        return builder.ToImmutable();
    }

    /// <summary>
    /// Semantic analysis of a candidate property or method.
    /// </summary>
    private static MemberInfo? ExtractMemberInfo(
        ISymbol memberSymbol,
        SymbolLookup symbols,
        CancellationToken ct)
    {
        if (memberSymbol is not (IPropertySymbol or IMethodSymbol))
            return null;

        var declarations = GetMemberDeclarations(memberSymbol, ct);
        var location = declarations.Count > 0
            ? declarations[0].GetLocation()
            : memberSymbol.Locations.FirstOrDefault();

        if (location is null)
            return null;

        // Find From* attributes.
        var fromAttributes = new List<(AttributeData attr, ResolveStrategyModel strategy)>();

        foreach (var attrData in memberSymbol.GetAttributes())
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
                memberSymbol.Name));
            hasErrors = true;
        }

        var (primaryAttr, primaryStrategy) = fromAttributes[0];

        // GTR001: Member must be partial.
        if (!IsPartialMember(declarations))
        {
            diagnostics ??= new List<Diagnostic>();
            diagnostics.Add(Diagnostic.Create(
                DiagnosticDescriptors.NonPartialMember,
                location,
                memberSymbol.Name));
            hasErrors = true;
        }

        // GTR002: Containing class must inherit from Godot.Node.
        var containingType = memberSymbol.ContainingType;
        if (!InheritsFromGodotNode(containingType, symbols.GodotNode))
        {
            diagnostics ??= new List<Diagnostic>();
            diagnostics.Add(Diagnostic.Create(
                DiagnosticDescriptors.NotANodeClass,
                location,
                memberSymbol.Name,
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
                memberSymbol.Name));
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
                memberSymbol.Name));
            hasErrors = true;
        }

        // Kind-specific analysis: a property resolves through its type, a
        // method through its return type plus an optional refresh parameter.
        MemberKind kind;
        ITypeSymbol memberType;
        string? refreshParameterName = null;

        if (memberSymbol is IPropertySymbol propSymbol)
        {
            kind = MemberKind.Property;
            memberType = propSymbol.Type;
        }
        else
        {
            var methodSymbol = (IMethodSymbol)memberSymbol;
            kind = MemberKind.Method;
            memberType = methodSymbol.ReturnType;

            // GTR007: the return type is the dependency, so void says nothing.
            if (methodSymbol.ReturnsVoid)
            {
                diagnostics ??= new List<Diagnostic>();
                diagnostics.Add(Diagnostic.Create(
                    DiagnosticDescriptors.MethodReturnsVoid,
                    location,
                    memberSymbol.Name));
                hasErrors = true;
            }

            // GTR009: the emitted call needs a concrete dependency type.
            if (methodSymbol.IsGenericMethod)
            {
                diagnostics ??= new List<Diagnostic>();
                diagnostics.Add(Diagnostic.Create(
                    DiagnosticDescriptors.GenericMethod,
                    location,
                    memberSymbol.Name));
                hasErrors = true;
            }

            // GTR008: at most one parameter, and it must be a by-value bool.
            if (!TryGetRefreshParameter(methodSymbol, out refreshParameterName))
            {
                diagnostics ??= new List<Diagnostic>();
                diagnostics.Add(Diagnostic.Create(
                    DiagnosticDescriptors.InvalidMethodParameters,
                    location,
                    memberSymbol.Name));
                hasErrors = true;
            }
        }

        // Nullability is the source of truth for optionality: a nullable type
        // resolves to null when no provider is found, a non-nullable one throws.
        var isOptional = memberType.NullableAnnotation == NullableAnnotation.Annotated;

        // The declared type is repeated verbatim, annotations included, so the
        // implementing declaration matches the defining one (CS9256/CS8826/CS8603).
        var typeName = memberType.ToDisplayString(DeclaredTypeFormat);

        // Resolve<T>/ResolveOptional<T> are constrained to `where T : class`,
        // so the type argument must never carry the nullable annotation.
        var resolveTypeName = NonNullableDisplayString(memberType);

        // Detect IEnumerable<T> / IReadOnlyList<T>.
        string? collectionElementTypeName = null;
        if (IsCollectionType(memberType, out var elementType))
            collectionElementTypeName = NonNullableDisplayString(elementType!);

        // Containing class info.
        var ns = containingType.ContainingNamespace?.IsGlobalNamespace == true
            ? null
            : containingType.ContainingNamespace?.ToDisplayString();

        var memberModel = new MemberModel(
            kind: kind,
            memberName: memberSymbol.Name,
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
            modifiers: BuildMemberModifiers(declarations, memberSymbol),
            refreshParameterName: refreshParameterName);

        return new MemberInfo(
            typeKey: containingType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            typeDeclaration: BuildTypeDeclaration(containingType),
            containingTypeDeclarations: BuildContainingTypeDeclarations(containingType),
            ns: ns,
            emitResolver: !HasInheritedResolver(containingType, symbols),
            member: memberModel,
            diagnostics: diagnostics,
            hasErrors: hasErrors);
    }

    /// <summary>
    /// Validates a resolution method's parameter list and, when it declares the
    /// optional refresh flag, hands back the parameter name to forward.
    /// </summary>
    private static bool TryGetRefreshParameter(IMethodSymbol method, out string? parameterName)
    {
        parameterName = null;

        if (method.Parameters.Length == 0)
            return true;

        if (method.Parameters.Length > 1)
            return false;

        var parameter = method.Parameters[0];

        if (parameter.Type.SpecialType != SpecialType.System_Boolean ||
            parameter.RefKind != RefKind.None ||
            parameter.IsParams)
        {
            return false;
        }

        parameterName = Emitter.EscapeIdentifier(parameter.Name);
        return true;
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
    /// (CS8800), and <c>new</c> is what silences CS0108 when the member
    /// intentionally hides a base one.
    /// </summary>
    private static string BuildMemberModifiers(
        List<MemberDeclarationSyntax> declarations,
        ISymbol memberSymbol)
    {
        if (declarations.Count == 0)
            return AccessibilityToString(memberSymbol.DeclaredAccessibility);

        var modifiers = new List<string>();

        foreach (var modifier in declarations[0].Modifiers)
        {
            if (!modifier.IsKind(SyntaxKind.PartialKeyword))
                modifiers.Add(modifier.ValueText);
        }

        return modifiers.Count == 0
            ? AccessibilityToString(memberSymbol.DeclaredAccessibility)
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
                DeclaresTrellisMember(definition, symbols))
            {
                return true;
            }
        }

        return false;
    }

    private static bool DeclaresTrellisMember(INamedTypeSymbol type, SymbolLookup symbols)
    {
        foreach (var member in type.GetMembers())
        {
            if (member is not (IPropertySymbol or IMethodSymbol))
                continue;

            foreach (var attrData in member.GetAttributes())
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

    private static List<MemberDeclarationSyntax> GetMemberDeclarations(
        ISymbol memberSymbol,
        CancellationToken ct)
    {
        var declarations = new List<MemberDeclarationSyntax>(
            memberSymbol.DeclaringSyntaxReferences.Length);

        foreach (var syntaxRef in memberSymbol.DeclaringSyntaxReferences)
        {
            ct.ThrowIfCancellationRequested();

            var syntax = syntaxRef.GetSyntax(ct);

            if (syntax is PropertyDeclarationSyntax or MethodDeclarationSyntax)
                declarations.Add((MemberDeclarationSyntax)syntax);
        }

        return declarations;
    }

    private static bool IsPartialMember(List<MemberDeclarationSyntax> declarations)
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
    /// Intermediate data carrier for a single member between extraction and grouping.
    /// </summary>
    internal sealed class MemberInfo
    {
        /// <summary>Fully qualified name of the containing type, used to group members.</summary>
        public string TypeKey { get; }

        public string TypeDeclaration { get; }
        public List<string> ContainingTypeDeclarations { get; }
        public string? Namespace { get; }
        public bool EmitResolver { get; }
        public MemberModel Member { get; }
        public List<Diagnostic>? Diagnostics { get; }
        public bool HasErrors { get; }

        public MemberInfo(
            string typeKey,
            string typeDeclaration,
            List<string> containingTypeDeclarations,
            string? ns,
            bool emitResolver,
            MemberModel member,
            List<Diagnostic>? diagnostics,
            bool hasErrors)
        {
            TypeKey = typeKey;
            TypeDeclaration = typeDeclaration;
            ContainingTypeDeclarations = containingTypeDeclarations;
            Namespace = ns;
            EmitResolver = emitResolver;
            Member = member;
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
