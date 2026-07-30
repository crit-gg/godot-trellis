using twodog.fixture;
using twodog.xunit;

namespace GodotTrellis.Tests;

[CollectionDefinition("GodotHeadless", DisableParallelization = true)]
public class GodotHeadlessCollection : ICollectionFixture<GodotHeadlessFixture>;