using System.Collections.Immutable;
using GodotTrellis.Generator;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace GodotTrellis.GeneratorTests;

/// <summary>
/// Runs <see cref="TrellisSourceGenerator"/> over in-memory source and reports
/// what the compiler makes of the result. The point of these tests is the
/// diagnostics: generated code that compiles but emits warnings is a bug.
/// </summary>
internal static class GeneratorHarness
{
    private static readonly CSharpParseOptions ParseOptions =
        new(LanguageVersion.Preview);

    private static readonly CSharpCompilationOptions CompilationOptions =
        new(OutputKind.DynamicallyLinkedLibrary,
            nullableContextOptions: NullableContextOptions.Enable);

    private static readonly ImmutableArray<MetadataReference> References = BuildReferences();

    public static GeneratorResult Run(string source, params MetadataReference[] extraReferences)
    {
        var compilation = CSharpCompilation.Create(
            "GeneratorTests",
            [CSharpSyntaxTree.ParseText(source, ParseOptions, path: "Test.cs")],
            References.Concat(extraReferences),
            CompilationOptions);

        var driver = CSharpGeneratorDriver.Create(
            [new TrellisSourceGenerator().AsSourceGenerator()],
            parseOptions: ParseOptions);

        driver = (CSharpGeneratorDriver)driver.RunGeneratorsAndUpdateCompilation(
            compilation, out var output, out var generatorDiagnostics);

        var generated = driver.GetRunResult().GeneratedTrees
            .ToDictionary(
                tree => Path.GetFileName(tree.FilePath),
                tree => tree.GetText().ToString());

        var diagnostics = output.GetDiagnostics()
            .Concat(generatorDiagnostics)
            .Where(d => d.Severity is DiagnosticSeverity.Warning or DiagnosticSeverity.Error)
            .Distinct()
            .ToImmutableArray();

        return new GeneratorResult(diagnostics, generated, output);
    }

    /// <summary>
    /// Compiles <paramref name="source"/> through the generator and returns the
    /// resulting assembly as a reference, so a second compilation can derive
    /// from types that already carry generated members.
    /// </summary>
    public static MetadataReference CompileToReference(string source, string assemblyName)
    {
        var result = Run(source);
        Assert.Empty(result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error));

        using var stream = new MemoryStream();
        var emitResult = result.Compilation.Emit(stream);

        Assert.True(
            emitResult.Success,
            $"emit failed:{Environment.NewLine}{string.Join(Environment.NewLine, emitResult.Diagnostics)}");

        stream.Position = 0;
        return MetadataReference.CreateFromStream(stream, filePath: assemblyName);
    }

    private static ImmutableArray<MetadataReference> BuildReferences()
    {
        var builder = ImmutableArray.CreateBuilder<MetadataReference>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var trustedAssemblies = (string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES");
        if (trustedAssemblies is not null)
        {
            foreach (var path in trustedAssemblies.Split(Path.PathSeparator))
            {
                if (path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) && seen.Add(path))
                {
                    builder.Add(MetadataReference.CreateFromFile(path));
                }
            }
        }

        foreach (var type in new[] { typeof(Godot.Node), typeof(DependencyResolver) })
        {
            var location = type.Assembly.Location;
            if (!string.IsNullOrEmpty(location) && seen.Add(location))
            {
                builder.Add(MetadataReference.CreateFromFile(location));
            }
        }

        return builder.ToImmutable();
    }
}

internal sealed class GeneratorResult
{
    public GeneratorResult(
        ImmutableArray<Diagnostic> diagnostics,
        IReadOnlyDictionary<string, string> generatedSources,
        Compilation compilation)
    {
        Diagnostics = diagnostics;
        GeneratedSources = generatedSources;
        Compilation = compilation;
    }

    public ImmutableArray<Diagnostic> Diagnostics { get; }

    public IReadOnlyDictionary<string, string> GeneratedSources { get; }

    public Compilation Compilation { get; }

    public string Describe()
    {
        return string.Join(
            Environment.NewLine,
            Diagnostics.Select(d =>
                $"{d.Severity} {d.Id} " +
                $"{Path.GetFileName(d.Location.SourceTree?.FilePath ?? "<none>")}" +
                $"({d.Location.GetLineSpan().StartLinePosition.Line + 1}): {d.GetMessage()}"));
    }

    public void AssertClean()
    {
        Assert.True(Diagnostics.IsEmpty, Describe());
    }

    public string Source(string hintName)
    {
        Assert.Contains(hintName, GeneratedSources.Keys);
        return GeneratedSources[hintName];
    }
}
