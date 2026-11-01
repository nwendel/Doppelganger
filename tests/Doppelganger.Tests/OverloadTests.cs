using Doppelganger.Tests.Contracts;

namespace Doppelganger.Tests;

public class OverloadTests
{
    [Fact]
    public void Overloads_with_the_same_arity_are_set_up_separately()
    {
        var mock = new Mock<IOverloads>();
        var overloads = mock.Instance;
        mock.Setup(b => b.Describe(It.IsAny<string>()).Returns("string"));
        mock.Setup(b => b.Describe(It.IsAny<object>()).Returns("object"));
        mock.Setup(b => b.Describe(It.IsAny<int?>()).Returns("int?"));
        mock.Setup(b => b.Describe<long>(It.IsAny<long>()).Returns("generic"));

        Assert.Equal("string", overloads.Describe("a"));
        Assert.Equal("object", overloads.Describe(new object()));
        Assert.Equal("int?", overloads.Describe((int?)1));
        Assert.Equal("generic", overloads.Describe<long>(1L));

        mock.Verify(c => c.Describe(It.IsAny<string>()), Times.Once);
        mock.Verify(c => c.Describe(It.IsAny<object>()), Times.Once);
        mock.Verify(c => c.Describe(It.IsAny<int?>()), Times.Once);
        mock.Verify(c => c.Describe<long>(It.IsAny<long>()), Times.Once);
    }

    [Fact]
    public void Overloads_that_differ_in_out_parameter_types()
    {
        var mock = new Mock<IOverloads>();
        var overloads = mock.Instance;
        mock.Setup(b => b.TryRead(out It.Out(5)).Returns(true));
        mock.Setup(b => b.TryRead(out It.Out("five")).Returns(true));

        Assert.True(overloads.TryRead(out int number));
        Assert.True(overloads.TryRead(out string? text));
        Assert.Equal(5, number);
        Assert.Equal("five", text);
        mock.Verify(c => c.TryRead(out int _), Times.Once);
        mock.Verify(c => c.TryRead(out string _), Times.Once);
    }

    [Fact]
    public void Overloads_that_differ_only_in_out_are_set_up_separately()
    {
        var mock = new Mock<IOverloads>();
        var overloads = mock.Instance;
        mock.Setup(b => b.TryRead("a").Returns(true));
        mock.Setup(b => b.TryRead(out It.Out("out")).Returns(true));

        Assert.True(overloads.TryRead("a"));
        Assert.False(overloads.TryRead("b"));
        Assert.True(overloads.TryRead(out string? text));
        Assert.Equal("out", text);
        mock.Verify(c => c.TryRead(It.IsAny<string>()), Times.Exactly(2));
        mock.Verify(c => c.TryRead(out string _), Times.Once);
    }

    [Fact]
    public void Overloads_that_differ_only_in_in_or_ref_are_set_up_separately()
    {
        var mock = new Mock<IOverloads>();
        var overloads = mock.Instance;
        var value = 2;
        mock.Setup(b => b.Measure(2).Returns(20));
        mock.Setup(b => b.Measure(in It.Ref(2)).Returns(200));
        mock.Setup(b => b.Swap(ref It.Ref(It.Is<int>(v => v > 5))).Callback((ref int v) => v = -v));

        Assert.Equal(20, overloads.Measure(2));
        Assert.Equal(200, overloads.Measure(in value));
        var big = 6;
        overloads.Swap(ref big);
        overloads.Swap(6);
        Assert.Equal(-6, big);
        mock.Verify(c => c.Measure(It.IsAny<int>()), Times.Once);
        mock.Verify(c => c.Measure(in It.Ref(It.IsAny<int>())), Times.Once);
        mock.Verify(c => c.Swap(6), Times.Once);
        mock.Verify(c => c.Swap(ref It.Ref(6)), Times.Once);
    }

    [Fact]
    public void Overloaded_indexers_are_set_up_separately()
    {
        var mock = new Mock<IOverloads>();
        var overloads = mock.Instance;
        mock.Setup(b => b.Indexer(1).Returns("by index"));
        mock.Setup(b => b.Indexer("a").Returns("by key"));

        Assert.Equal("by index", overloads[1]);
        Assert.Equal("by key", overloads["a"]);
        mock.Verify(c => c.Indexer(It.IsAny<string>()), Times.Once);
    }
}
