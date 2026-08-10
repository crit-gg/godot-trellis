namespace GodotTrellis.GeneratorTests;

/// <summary>
/// A [From*] partial method resolves exactly like a [From*] partial property.
/// The one addition is an optional bool parameter that forces a fresh tree walk.
/// </summary>
public class GeneratedMethodTests
{
    private const string Preamble = """
        using System.Collections.Generic;
        using Godot;
        using GodotTrellis;

        namespace Sample;

        public partial class Dep : Node;
        """;

    [Fact]
    public void ParameterlessMethodsResolveLikeProperties()
    {
        var result = GeneratorHarness.Run($$"""
            {{Preamble}}

            public partial class Consumer : Node
            {
                [FromAncestor]
                public partial Dep? GetAThing();

                [FromSibling]
                public partial Dep GetRequired();

                [FromGroup("stuff")]
                public partial IEnumerable<Dep?> GetTheThings();
            }
            """);

        result.AssertClean();

        var generated = result.Source("Sample.Consumer.g.cs");
        Assert.Contains("public partial global::Sample.Dep? GetAThing()", generated);
        Assert.Contains("ResolveOptional<global::Sample.Dep>", generated);
        Assert.Contains("public partial global::Sample.Dep GetRequired()", generated);
        Assert.Contains("Resolve<global::Sample.Dep>", generated);
        Assert.Contains("ResolveAll<global::Sample.Dep>", generated);

        // No parameter means nothing to forward.
        Assert.DoesNotContain("forceRefresh", generated);
    }

    [Fact]
    public void BoolParameterIsForwardedAsForceRefresh()
    {
        var result = GeneratorHarness.Run($$"""
            {{Preamble}}

            public partial class Consumer : Node
            {
                [FromAncestor]
                public partial Dep? GetAThing(bool ignoreCache);

                [FromChild]
                public partial IEnumerable<Dep?> GetTheThings(bool skipCache);
            }
            """);

        result.AssertClean();

        var generated = result.Source("Sample.Consumer.g.cs");
        Assert.Contains("GetAThing(bool ignoreCache)", generated);
        Assert.Contains("forceRefresh: ignoreCache", generated);
        Assert.Contains("GetTheThings(bool skipCache)", generated);
        Assert.Contains("forceRefresh: skipCache", generated);
    }

    [Fact]
    public void ParameterlessAndRefreshingOverloadsCoexist()
    {
        var result = GeneratorHarness.Run($$"""
            {{Preamble}}

            public partial class Consumer : Node
            {
                [FromAncestor]
                public partial Dep? GetAThing();

                [FromAncestor]
                public partial Dep? GetAThing(bool ignoreCache);
            }
            """);

        result.AssertClean();

        var generated = result.Source("Sample.Consumer.g.cs");
        Assert.Contains("GetAThing()", generated);
        Assert.Contains("GetAThing(bool ignoreCache)", generated);
    }

    [Fact]
    public void DefaultParameterValueIsNotRepeated()
    {
        // Repeating it on the implementing declaration is CS1066.
        var result = GeneratorHarness.Run($$"""
            {{Preamble}}

            public partial class Consumer : Node
            {
                [FromAncestor]
                public partial Dep? GetAThing(bool ignoreCache = true);
            }
            """);

        result.AssertClean();

        var generated = result.Source("Sample.Consumer.g.cs");
        Assert.Contains("GetAThing(bool ignoreCache)", generated);
        Assert.DoesNotContain("ignoreCache = true", generated);
    }

    [Fact]
    public void ParameterNameIsCopiedFromTheDeclaration()
    {
        // A different name is a signature difference (CS8826), and a keyword
        // name has to keep its escape.
        var result = GeneratorHarness.Run($$"""
            {{Preamble}}

            public partial class Consumer : Node
            {
                [FromAncestor]
                public partial Dep? GetAThing(bool @new);
            }
            """);

        result.AssertClean();
        Assert.Contains("GetAThing(bool @new)", result.Source("Sample.Consumer.g.cs"));
    }

    [Fact]
    public void MethodsHonourAttributeOptionsAndModifiers()
    {
        var result = GeneratorHarness.Run($$"""
            {{Preamble}}

            public partial class Consumer : Node
            {
                [FromOwner(UseSceneFilePath = true, Transient = true)]
                internal partial Dep? GetOwned(bool ignoreCache);

                [FromChild(Deep = true, DisableCache = true)]
                protected partial Dep? GetUncached();

                [FromGroup("services")]
                private partial Dep? GetService();
            }
            """);

        result.AssertClean();

        var generated = result.Source("Sample.Consumer.g.cs");
        Assert.Contains("useSceneFilePath: true, transient: true, forceRefresh: ignoreCache", generated);
        Assert.Contains("deep: true, cache: false", generated);
        Assert.Contains("internal partial", generated);
        Assert.Contains("protected partial", generated);
        Assert.Contains("private partial", generated);
    }

    [Fact]
    public void MethodsAndPropertiesShareOneGeneratedClass()
    {
        var result = GeneratorHarness.Run($$"""
            {{Preamble}}

            public partial class Consumer : Node
            {
                [FromAncestor]
                public partial Dep? Prop { get; }

                [FromChild]
                public partial Dep? GetIt(bool ignoreCache);
            }
            """);

        result.AssertClean();

        var generated = result.Source("Sample.Consumer.g.cs");
        Assert.Contains("Prop", generated);
        Assert.Contains("GetIt(bool ignoreCache)", generated);
        Assert.Single(result.GeneratedSources);
    }

    [Fact]
    public void MethodOnlyBaseClassStillOwnsTheResolver()
    {
        var result = GeneratorHarness.Run($$"""
            {{Preamble}}

            public partial class Base : Node
            {
                [FromAncestor]
                public partial Dep? GetBase();
            }

            public partial class Derived : Base
            {
                [FromChild]
                public partial Dep? GetDerived();
            }
            """);

        result.AssertClean();

        Assert.Contains("DependencyResolver GDTrellis", result.Source("Sample.Base.g.cs"));
        Assert.DoesNotContain("DependencyResolver GDTrellis", result.Source("Sample.Derived.g.cs"));
    }

    [Fact]
    public void VoidReturnIsReported()
    {
        var result = GeneratorHarness.Run($$"""
            {{Preamble}}

            public partial class Consumer : Node
            {
                [FromAncestor]
                public partial void GetNothing();
            }
            """);

        Assert.Contains(result.Diagnostics, d => d.Id == "GTR007");
        Assert.Empty(result.GeneratedSources);
    }

    [Theory]
    [InlineData("public partial Dep? Get(bool a, int b);")]
    [InlineData("public partial Dep? Get(int n);")]
    [InlineData("public partial Dep? Get(ref bool flag);")]
    [InlineData("public partial Dep? Get(out bool flag);")]
    [InlineData("public partial Dep? Get(params bool[] flags);")]
    public void UnsupportedParametersAreReported(string declaration)
    {
        var result = GeneratorHarness.Run($$"""
            {{Preamble}}

            public partial class Consumer : Node
            {
                [FromAncestor]
                {{declaration}}
            }
            """);

        Assert.Contains(result.Diagnostics, d => d.Id == "GTR008");
        Assert.Empty(result.GeneratedSources);
    }

    [Fact]
    public void GenericMethodIsReported()
    {
        var result = GeneratorHarness.Run($$"""
            {{Preamble}}

            public partial class Consumer : Node
            {
                [FromAncestor]
                public partial T? Get<T>() where T : class;
            }
            """);

        Assert.Contains(result.Diagnostics, d => d.Id == "GTR009");
        Assert.Empty(result.GeneratedSources);
    }

    [Fact]
    public void NonPartialMethodIsReported()
    {
        var result = GeneratorHarness.Run($$"""
            {{Preamble}}

            public partial class Consumer : Node
            {
                [FromAncestor]
                public Dep? Get() => null;
            }
            """);

        Assert.Contains(result.Diagnostics, d => d.Id == "GTR001");
    }

    [Fact]
    public void BadMethodDoesNotSuppressItsSiblings()
    {
        var result = GeneratorHarness.Run($$"""
            {{Preamble}}

            public partial class Consumer : Node
            {
                [FromAncestor]
                public partial Dep? Bad(int n);

                [FromChild]
                public partial Dep? Good();
            }
            """);

        Assert.Contains(result.Diagnostics, d => d.Id == "GTR008");

        var generated = result.Source("Sample.Consumer.g.cs");
        Assert.Contains("Good()", generated);
        Assert.DoesNotContain("Bad(", generated);
    }

    [Fact]
    public void MethodsWorkOnNestedAndGenericClasses()
    {
        var result = GeneratorHarness.Run($$"""
            {{Preamble}}

            public partial class Outer
            {
                public partial class Inner : Node
                {
                    [FromAncestor]
                    public partial Dep? Get(bool ignoreCache);
                }
            }

            public partial class Generic<T> : Node where T : class
            {
                [FromChild]
                public partial Dep? Get();
            }
            """);

        result.AssertClean();

        Assert.Contains("Get(bool ignoreCache)", result.Source("Sample.Outer.Inner.g.cs"));
        Assert.Contains("Get()", result.Source("Sample.Generic_T_.g.cs"));
    }
}
