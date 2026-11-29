using System.Diagnostics.CodeAnalysis;

namespace Doppelganger.Isolation.Tests;

[CollectionDefinition(Name)]
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "An xUnit collection definition")]
public sealed class ClockCollection : ICollectionFixture<ClockFixture>
{
    public const string Name = "Clock";
}
