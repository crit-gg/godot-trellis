using Microsoft.CodeAnalysis;

namespace GodotTrellis.GeneratorTests;

/// <summary>
/// Every scenario here must compile without a single warning. Generated code
/// participates in the user's build, so a warning it causes is one the user
/// cannot fix.
/// </summary>
public class GeneratedCodeDiagnosticTests
{
    [Fact]
    public void NullablePropertyKeepsItsAnnotation()
    {
        var result = GeneratorHarness.Run("""
            using Godot;
            using GodotTrellis;

            namespace Sample;

            public partial class Stats : Node;

            public partial class Vitals : Node
            {
                [FromAncestor]
                public partial Stats? Optional { get; }

                [FromChild]
                public partial Stats Required { get; }
            }
            """);

        result.AssertClean();

        var generated = result.Source("Sample.Vitals.g.cs");

        // Without the annotation the defining and implementing declarations
        // differ (CS9256) and the optional resolve leaks a null (CS8603).
        Assert.Contains("partial global::Sample.Stats? Optional", generated);
        Assert.Contains("ResolveOptional<global::Sample.Stats>", generated);
        Assert.Contains("partial global::Sample.Stats Required", generated);
        Assert.Contains("Resolve<global::Sample.Stats>", generated);
    }

    [Fact]
    public void DerivedClassReusesTheInheritedResolver()
    {
        var result = GeneratorHarness.Run("""
            using Godot;
            using GodotTrellis;

            namespace Sample;

            public partial class Thing : Node;

            public partial class Spawner : Node
            {
                [FromAncestor]
                public partial Thing Dep { get; }
            }

            public partial class TimedSpawner : Spawner
            {
                [FromAncestor]
                public partial Thing Other { get; }
            }

            public partial class DeeperSpawner : TimedSpawner
            {
                [FromChild]
                public partial Thing Third { get; }
            }
            """);

        result.AssertClean();

        Assert.Contains("GDTrellis", result.Source("Sample.Spawner.g.cs"));
        Assert.DoesNotContain("DependencyResolver GDTrellis", result.Source("Sample.TimedSpawner.g.cs"));
        Assert.DoesNotContain("DependencyResolver GDTrellis", result.Source("Sample.DeeperSpawner.g.cs"));
    }

    [Fact]
    public void DerivedClassInAnotherAssemblyDeclaresItsOwnResolver()
    {
        // The inherited resolver is internal, so it is not visible here and
        // redeclaring it hides nothing.
        var library = GeneratorHarness.CompileToReference(
            """
            using Godot;
            using GodotTrellis;

            namespace Lib;

            public partial class LibDep : Node;

            public partial class LibBase : Node
            {
                [FromAncestor]
                public partial LibDep? Dep { get; }
            }
            """,
            "Lib.dll");

        var result = GeneratorHarness.Run(
            """
            using GodotTrellis;
            using Lib;

            namespace App;

            public partial class AppNode : LibBase
            {
                [FromChild]
                public partial LibDep? Own { get; }
            }
            """,
            library);

        result.AssertClean();
        Assert.Contains("DependencyResolver GDTrellis", result.Source("App.AppNode.g.cs"));
    }

    [Fact]
    public void ExplicitModifiersArePropagatedToTheImplementation()
    {
        var result = GeneratorHarness.Run("""
            using Godot;
            using GodotTrellis;

            namespace Sample;

            public partial class Dep : Node;

            public partial class HiddenBase : Node
            {
                public Dep? Shadowed { get; }
                public virtual Dep? Virt => null;
            }

            public partial class Derived : HiddenBase
            {
                [FromAncestor]
                public new partial Dep? Shadowed { get; }

                [FromChild]
                public override partial Dep? Virt { get; }
            }
            """);

        result.AssertClean();

        var generated = result.Source("Sample.Derived.g.cs");
        Assert.Contains("public new partial global::Sample.Dep? Shadowed", generated);
        Assert.Contains("public override partial global::Sample.Dep? Virt", generated);
    }

    [Fact]
    public void CollectionPropertiesResolveWithoutWarnings()
    {
        var result = GeneratorHarness.Run("""
            using System.Collections.Generic;
            using Godot;
            using GodotTrellis;

            namespace Sample;

            public partial class Item : Node;

            public partial class Bag : Node
            {
                [FromChild(Deep = true)]
                public partial IEnumerable<Item> Items { get; }

                [FromGroup("stuff")]
                public partial IReadOnlyList<Item> Listed { get; }

                [FromChild]
                public partial IEnumerable<Item>? Maybe { get; }

                [FromSibling]
                public partial IEnumerable<Item?> Nullable { get; }
            }
            """);

        result.AssertClean();

        // The element type is the generic argument to ResolveAll<T>, which is
        // constrained to `where T : class` and so must not be annotated.
        Assert.Contains("ResolveAll<global::Sample.Item>", result.Source("Sample.Bag.g.cs"));
    }

    [Fact]
    public void NestedAndGenericClassesGenerateInPlace()
    {
        var result = GeneratorHarness.Run("""
            using Godot;
            using GodotTrellis;

            namespace Sample;

            public partial class Dep : Node;

            public partial class Outer
            {
                public partial class Inner : Node
                {
                    [FromAncestor]
                    public partial Dep? Value { get; }
                }
            }

            public partial class Generic<T> : Node where T : class
            {
                [FromChild]
                public partial Dep? Value { get; }
            }
            """);

        result.AssertClean();

        var nested = result.Source("Sample.Outer.Inner.g.cs");
        Assert.Contains("public partial class Outer", nested);
        Assert.Contains("public partial class Inner", nested);

        Assert.Contains("public partial class Generic<T>", result.Source("Sample.Generic_T_.g.cs"));
    }

    [Fact]
    public void SourceIsGeneratedForClassesInTheGlobalNamespace()
    {
        var result = GeneratorHarness.Run("""
            using Godot;
            using GodotTrellis;

            public partial class RootDep : Node;

            public partial class RootConsumer : Node
            {
                [FromAncestor]
                public partial RootDep? Dep { get; }

                [FromChild]
                protected partial RootDep? Prot { get; }

                [FromSibling]
                internal partial RootDep? Intern { get; }
            }
            """);

        result.AssertClean();
        Assert.DoesNotContain("namespace", result.Source("RootConsumer.g.cs"));
    }

    [Fact]
    public void KeywordNamesAreEscaped()
    {
        var result = GeneratorHarness.Run("""
            using Godot;
            using GodotTrellis;

            namespace Sample;

            public partial class Dep : Node;

            public sealed partial class @class : Node
            {
                [FromChild(Deep = true)]
                public partial Dep? @event { get; }
            }
            """);

        result.AssertClean();
        Assert.Contains("partial class @class", result.Source("Sample._class.g.cs"));
    }

    [Fact]
    public void NonPartialEnclosingTypeIsReported()
    {
        var result = GeneratorHarness.Run("""
            using Godot;
            using GodotTrellis;

            namespace Sample;

            public partial class Dep : Node;

            public static class Outer
            {
                public partial class Inner : Node
                {
                    [FromAncestor]
                    public partial Dep? Value { get; }
                }
            }
            """);

        Assert.Contains(result.Diagnostics, d => d.Id == "GTR006");

        // Nothing is emitted for the class, so no cascade of generator-authored
        // errors on top of the one actionable diagnostic.
        Assert.DoesNotContain("Sample.Outer.Inner.g.cs", result.GeneratedSources.Keys);
    }

    [Theory]
    [InlineData("[FromAncestor(Transient = true)]")]
    [InlineData("[FromChild(Deep = true, DisableCache = true)]")]
    [InlineData("[FromOwner(UseSceneFilePath = true)]")]
    [InlineData("[FromGroup(\"services\")]")]
    [InlineData("[FromSibling]")]
    public void EveryStrategyGeneratesCleanCode(string attribute)
    {
        var result = GeneratorHarness.Run($$"""
            using Godot;
            using GodotTrellis;

            namespace Sample;

            public interface IService;

            public sealed partial class Consumer : Node
            {
                {{attribute}}
                public partial IService? Optional { get; }
            }
            """);

        result.AssertClean();
    }

    [Fact]
    public void GeneratedCodeDoesNotDependOnUnqualifiedNames()
    {
        // A user type or namespace called GodotTrellis must not shadow the
        // library's own namespace inside generated code.
        var result = GeneratorHarness.Run("""
            using Godot;
            using Attr = GodotTrellis;

            namespace Sample.GodotTrellis;

            public partial class Dep : Node;

            public partial class Consumer : Node
            {
                [Attr::FromAncestor]
                public partial Dep? Value { get; }
            }
            """);

        result.AssertClean();
    }

    [Fact]
    public void PropertiesInErrorAreSkippedWithoutBreakingTheRest()
    {
        var result = GeneratorHarness.Run("""
            using Godot;
            using GodotTrellis;

            namespace Sample;

            public partial class Dep : Node;

            public partial class Consumer : Node
            {
                [FromGroup("")]
                public partial Dep? Bad { get; }

                [FromChild]
                public partial Dep? Good { get; }
            }
            """);

        Assert.Contains(result.Diagnostics, d => d.Id == "GTR003");

        var generated = result.Source("Sample.Consumer.g.cs");
        Assert.Contains("Good", generated);
        Assert.DoesNotContain("Bad", generated);
    }
}
