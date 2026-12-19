using Doppelganger.Isolation.Target;

namespace Doppelganger.Isolation.Tests;

/// <summary>
/// Parameters declared dynamic on the members only Doppelganger.Isolation can mock. The code under test passes typed
/// arguments, so its calls are bound at compile time and reach the mock.
/// </summary>
public class DynamicParameterTests
{
    [Fact]
    public void Setup_NonVirtualDynamicParameter_MatchesValue()
    {
        var store = new Mock<PayloadStore>();
        store.Setup(b => b.Echo(5, Any<int>()).Returns("five"));
        var service = new PayloadService(store.Instance);

        Assert.Equal("five", service.Echo(5));
        Assert.Null(service.Echo("a"));
        store.Verify(c => c.Echo(Any<object>(), 1), t => t.Exactly(2));
    }

    [Fact]
    public void Setup_NonVirtualOutDynamicParameter_AssignsTheValue()
    {
        var store = new Mock<PayloadStore>();
        store.Setup(b => b.TryGet(1, out Out<object>("value")).Returns(true));
        var service = new PayloadService(store.Instance);

        Assert.Equal("value", service.TryGet(1));
        Assert.Null(service.TryGet(2));
    }

    [Fact]
    public void Setup_StaticDynamicParameter_MatchesValueUntilDisposed()
    {
        var service = new PayloadService(new Mock<PayloadStore>().Instance);

        using (var store = new StaticMock<PayloadStore>())
        {
            store.Setup(s => s.Describe(5).Returns("five"));

            Assert.Equal("five", service.Describe(5));
            Assert.Null(service.Describe(6));
            store.Verify(s => s.Describe(Any<object>()), t => t.Exactly(2));
        }

        Assert.Throws<InvalidOperationException>(() => service.Describe(5));
    }

    [Fact]
    public void Setup_StaticClassDynamicParameter_MatchesValue()
    {
        using var format = new PayloadFormatStaticMock();
        format.Setup(s => s.Format(Any<object>(v => v is int)).Returns("a number"));
        var service = new PayloadService(new Mock<PayloadStore>().Instance);

        Assert.Equal("a number", service.Format(5));
        Assert.Null(service.Format("a"));
        format.Verify(s => s.Format("a"), t => t.Once);
    }

    [Fact]
    public void SetupExtension_DynamicParameter_AppliesToMockInstanceOnly()
    {
        var shape = new Mock<IShape>();
        shape.SetupExtension(e => e.Tag(1).Returns("one"));
        shape.SetupExtension(e => e.Tagged(2).Returns("two"));
        var service = new PayloadService(new Mock<PayloadStore>().Instance);

        Assert.Equal("one", service.Tag(shape.Instance, 1));
        Assert.Equal("two", service.Tagged(shape.Instance, 2));
        Assert.Equal("square 1", service.Tag(new Square(), 1));
        Assert.Equal("tagged square 2", service.Tagged(new Square(), 2));
        shape.VerifyExtension(e => e.Tag(Any<object>()), t => t.Once);
        shape.VerifyExtension(e => e.Tagged(2), t => t.Once);
    }

    [Fact]
    public void SetupExtension_StaticDynamicParameter_MatchesValue()
    {
        using var store = new StaticMock<PayloadStore>();
        store.SetupExtension(e => e.Summarize(5).Returns("five"));
        var service = new PayloadService(new Mock<PayloadStore>().Instance);

        Assert.Equal("five", service.Summarize(5));
        store.VerifyExtension(e => e.Summarize(Any<object>()), t => t.Once);
    }

    private sealed class Square : IShape
    {
        public string Name => "square";

        public double Area() => 4;
    }
}
