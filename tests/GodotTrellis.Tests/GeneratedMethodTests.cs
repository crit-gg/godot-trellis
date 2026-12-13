using Godot;
using twodog.Testing;
using twodog.Testing.Xunit;

namespace GodotTrellis.Tests;

/// <summary>
/// Generated [From*] methods behave like generated properties, plus the
/// optional bool parameter that forces a fresh tree walk.
/// </summary>
[Collection<HeadlessCollection>]
public class GeneratedMethodTests(HeadlessFixture godot)
{
    [Fact]
    public void ParameterlessMethod_CachesAfterTheFirstCall()
    {
        WithTestRoot(testRoot =>
        {
            var node = new MethodConsumerNode();
            testRoot.AddChild(node);

            var first = new GeneratedProviderNode();
            node.AddChild(first);

            Assert.Same(first, node.Find());

            ReplaceChild(node, first, out var second);

            Assert.Same(first, node.Find());

            second.Free();
        });
    }

    [Fact]
    public void RefreshParameter_WalksAgainAndUpdatesTheCache()
    {
        WithTestRoot(testRoot =>
        {
            var node = new MethodConsumerNode();
            testRoot.AddChild(node);

            var first = new GeneratedProviderNode();
            node.AddChild(first);

            Assert.Same(first, node.Find());

            ReplaceChild(node, first, out var second);

            // true re-walks the tree...
            Assert.Same(second, node.Find(ignoreCache: true));

            // ...and the refreshed value is what the cache now holds, so the
            // two overloads cannot drift apart.
            Assert.Same(second, node.Find());
        });
    }

    [Fact]
    public void RefreshParameter_False_StillReadsTheCache()
    {
        WithTestRoot(testRoot =>
        {
            var node = new MethodConsumerNode();
            testRoot.AddChild(node);

            var first = new GeneratedProviderNode();
            node.AddChild(first);

            Assert.Same(first, node.Find());

            ReplaceChild(node, first, out var second);

            Assert.Same(first, node.Find(ignoreCache: false));

            second.Free();
        });
    }

    [Fact]
    public void CollectionMethod_RefreshesOnDemand()
    {
        WithTestRoot(testRoot =>
        {
            var node = new MethodConsumerNode();
            testRoot.AddChild(node);
            node.AddChild(new GeneratedProviderNode());

            Assert.Single(node.FindAll());

            node.AddChild(new GeneratedProviderNode());

            Assert.Single(node.FindAll());
            Assert.Equal(2, node.FindAll(ignoreCache: true).Count);
            Assert.Equal(2, node.FindAll().Count);
        });
    }

    [Fact]
    public void RequiredMethod_Throws_WhenNothingProvides()
    {
        WithTestRoot(testRoot =>
        {
            var node = new MethodConsumerNode();
            testRoot.AddChild(node);

            Assert.Throws<DependencyNotFoundException>(() => node.Required());
        });
    }

    [Fact]
    public void Method_HonoursTestOverrides_EvenWhenRefreshing()
    {
        var node = new MethodConsumerNode();
        var service = new GeneratedService();

        try
        {
            node.GDTrellis.Override<IGeneratedService>(service);

            Assert.Same(service, node.Find());
            Assert.Same(service, node.Find(ignoreCache: true));
        }
        finally
        {
            node.Free();
        }
    }

    private static void ReplaceChild(Node parent, Node existing, out GeneratedProviderNode replacement)
    {
        parent.RemoveChild(existing);
        existing.Free();

        replacement = new GeneratedProviderNode();
        parent.AddChild(replacement);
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

internal partial class MethodConsumerNode : Node
{
    [FromChild]
    internal partial IGeneratedService? Find();

    [FromChild]
    internal partial IGeneratedService? Find(bool ignoreCache);

    [FromChild(Deep = true)]
    internal partial IReadOnlyList<IGeneratedService> FindAll();

    [FromChild(Deep = true)]
    internal partial IReadOnlyList<IGeneratedService> FindAll(bool ignoreCache);

    [FromAncestor]
    internal partial IGeneratedService Required();
}
