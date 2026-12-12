using Doppelganger.Tests.Contracts;

namespace Doppelganger.Tests;

public class DefaultValueTests
{
    [Fact]
    public async Task Loose_CollectionInterfacesAndTypes_ReturnEmpty()
    {
        var collections = new Mock<ICollections>().Instance;

        Assert.Empty(collections.Array());
        Assert.Empty(collections.Enumerable());
        Assert.Empty(collections.Collection());
        Assert.Empty(collections.List());
        Assert.Empty(collections.ReadOnlyCollection());
        Assert.Empty(collections.ReadOnlyList());
        Assert.Empty(collections.Set());
        Assert.Empty(collections.ReadOnlySet());
        Assert.Empty(collections.Dictionary());
        Assert.Empty(collections.ReadOnlyDictionary());
        Assert.Empty(collections.NonGenericEnumerable());
        Assert.Empty(collections.NonGenericCollection());
        Assert.Empty(collections.NonGenericList());
        Assert.Empty(collections.ConcreteList());
        Assert.Empty(collections.ConcreteDictionary());
        Assert.Empty(collections.ConcreteSet());
        Assert.Empty(await collections.ReadListAsync());
        Assert.Empty(await collections.EnumerableValueAsync());
        await collections.CompletedValueAsync();
        Assert.Equal(0, await collections.NumberValueAsync());
        Assert.True(collections.TryGetList(out var list) is false && list.Count == 0);
        Assert.Null(collections.Text());

        var count = 0;
        await foreach (var unused in collections.AsyncEnumerable())
        {
            count++;
        }

        Assert.Equal(0, count);
    }

    [Fact]
    public void Loose_MutableCollections_AreNewOnEveryCall()
    {
        var collections = new Mock<ICollections>().Instance;

        collections.List().Add(1);
        collections.ConcreteList().Add(1);

        Assert.Empty(collections.List());
        Assert.Empty(collections.ConcreteList());
        Assert.NotSame(collections.Dictionary(), collections.Dictionary());
    }
}
