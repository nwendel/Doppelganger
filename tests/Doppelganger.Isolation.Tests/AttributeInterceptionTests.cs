namespace Doppelganger.Isolation.Tests;

public class AttributeInterceptionTests
{
    [Fact]
    public void StaticMethod_CalledTwice_RunsItsBodyOnce()
    {
        Assert.Equal(49, Memoized.Square(7));
        Assert.Equal(49, Memoized.Square(7));
        Assert.Equal(64, Memoized.Square(8));

        Assert.Equal(2, Memoized.Squares);
    }

    [Fact]
    public void InstanceMethod_EachInstance_GetsItsOwnResults()
    {
        var first = new Memoized();
        var second = new Memoized();

        Assert.Equal(2, first.Add(1));
        Assert.Equal(2, first.Add(1));
        Assert.Equal(2, second.Add(1));

        Assert.Equal(1, first.Adds);
        Assert.Equal(1, second.Adds);
    }

    [Fact]
    public void GenericMethod_EachInstantiation_IsIntercepted()
    {
        Assert.Equal("a", Memoized.Echo("a"));
        Assert.Equal("a", Memoized.Echo("a"));
        Assert.Equal(1, Memoized.Echo(1));
        Assert.Equal(1, Memoized.Echo(1));

        Assert.Equal(2, Memoized.Echoes);
    }

    [Fact]
    public async Task AsyncMethod_CalledTwice_ReturnsTheSameTask()
    {
        Assert.Equal(30, await Memoized.LoadAsync(3));
        Assert.Equal(30, await Memoized.LoadAsync(3));

        Assert.Equal(1, Memoized.Loads);
    }

    [Fact]
    public void SeveralAttributes_RunInTheOrderTheyAreWritten()
    {
        Memoized.CountedOutside(1);
        Memoized.CountedOutside(1);
        Memoized.CountedInside(1);
        Memoized.CountedInside(1);

        // Counted before the cache answers, or only when it doesn't
        Assert.Equal(2, CountCallsAttribute.Of(nameof(Memoized.CountedOutside)));
        Assert.Equal(1, CountCallsAttribute.Of(nameof(Memoized.CountedInside)));
        Assert.Equal(1, Memoized.OuterCounts);
        Assert.Equal(1, Memoized.InnerCounts);
    }

    [Fact]
    public void ByReferenceArguments_PassThrough()
    {
        var value = 4;

        Assert.True(Memoized.TryDouble(ref value, out var text));

        Assert.Equal(8, value);
        Assert.Equal("8", text);
        Assert.Equal(1, CountCallsAttribute.Of(nameof(Memoized.TryDouble)));
    }

    [Fact]
    public void Exception_IsThrownAsIs()
    {
        var exception = Assert.Throws<InvalidOperationException>(() => Memoized.Fail(1));

        Assert.Equal("Failed 1", exception.Message);
        Assert.Equal(1, CountCallsAttribute.Of(nameof(Memoized.Fail)));
    }
}
