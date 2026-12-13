using Godot;
using twodog.Testing;
using twodog.Testing.Xunit;

namespace GodotTrellis.Tests;

/// <summary>
/// Exercises the code the source generator actually emits, rather than calling
/// <see cref="DependencyResolver"/> by hand.
/// </summary>
[Collection<HeadlessCollection>]
public class GeneratedPropertyTests(HeadlessFixture godot)
{
    [Fact]
    public void OptionalProperty_IsNull_WhenNothingProvides()
    {
        WithTestRoot(testRoot =>
        {
            var node = new GeneratedBaseNode();
            testRoot.AddChild(node);

            Assert.Null(node.BaseService);
        });
    }

    [Fact]
    public void RequiredProperty_Throws_WhenNothingProvides()
    {
        WithTestRoot(testRoot =>
        {
            var node = new GeneratedRequiredNode();
            testRoot.AddChild(node);

            Assert.Throws<DependencyNotFoundException>(() => node.Service);
        });
    }

    [Fact]
    public void CollectionProperty_CollectsMatchingDescendants()
    {
        WithTestRoot(testRoot =>
        {
            var node = new GeneratedCollectionNode();
            testRoot.AddChild(node);

            var first = new GeneratedProviderNode();
            var second = new GeneratedProviderNode();
            node.AddChild(first);
            first.AddChild(second);

            Assert.Equal(2, node.Services.Count);
        });
    }

    /// <summary>
    /// A derived node inherits the base class's resolver instead of shadowing
    /// it, so the whole hierarchy shares one cache and one set of overrides.
    /// </summary>
    [Fact]
    public void DerivedNode_SharesOneResolverWithItsBase()
    {
        var node = new GeneratedDerivedNode();
        var service = new GeneratedService();

        try
        {
            node.GDTrellis.Override<IGeneratedService>(service);

            Assert.Same(service, node.BaseService);
            Assert.Same(service, node.DerivedService);
        }
        finally
        {
            node.Free();
        }
    }

    private void WithTestRoot(Action<Node> testBody)
    {
        var testRoot = new Node
        {
            Name = $"TestRoot_{Guid.NewGuid():N}"
        };

        godot.Tree.Root.AddChild(testRoot);

        try
        {
            testBody(testRoot);
        }
        finally
        {
            if (testRoot.GetParent() is not null)
            {
                testRoot.GetParent().RemoveChild(testRoot);
            }

            testRoot.Free();
        }
    }
}

internal interface IGeneratedService;

internal sealed class GeneratedService : IGeneratedService;

internal partial class GeneratedProviderNode : Node, IGeneratedService;

internal partial class GeneratedBaseNode : Node
{
    [FromAncestor]
    internal partial IGeneratedService? BaseService { get; }
}

internal partial class GeneratedDerivedNode : GeneratedBaseNode
{
    [FromChild]
    internal partial IGeneratedService? DerivedService { get; }
}

internal partial class GeneratedRequiredNode : Node
{
    [FromAncestor]
    internal partial IGeneratedService Service { get; }
}

internal partial class GeneratedCollectionNode : Node
{
    [FromChild(Deep = true)]
    internal partial IReadOnlyList<IGeneratedService> Services { get; }
}
