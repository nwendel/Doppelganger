using Doppelganger.Tests.Contracts;
using static Doppelganger.Arguments;

namespace Doppelganger.Tests;

public class DynamicParameterTests
{
    [Fact]
    public void Setup_DynamicParameter_MatchesValue()
    {
        var mock = new Mock<IDynamicService>();
        mock.Setup(b => b.Echo(5, 1).Returns("five"));

        Assert.Equal("five", (string)mock.Instance.Echo(5, 1));
        Assert.Null(mock.Instance.Echo(6, 1));
    }

    [Fact]
    public void Verify_DynamicParameterWithMatcher_CountsCalls()
    {
        var mock = new Mock<IDynamicService>();
        mock.Instance.Echo("a", 1);

        mock.Verify(c => c.Echo(Any<object>(), 1), t => t.Once);
    }

    [Fact]
    public void Setup_OutDynamicParameter_SetsValue()
    {
        var mock = new Mock<IDynamicService>();
        mock.Setup(b => b.TryGet(1, out Out<object>("value")).Returns(true));

        Assert.True(mock.Instance.TryGet(1, out var value));
        Assert.Equal("value", (string)value);
    }

    [Fact]
    public void Setup_RefAndInDynamicParameters_Match()
    {
        var mock = new Mock<IDynamicService>();
        mock.Setup(b => b.Read(Any<object>()).Returns("read"));
        mock.Setup(b => b.Swap(ref Ref<object>(1)).Callback((ref dynamic value) => value = 2));
        dynamic value = 1;

        mock.Instance.Swap(ref value);

        Assert.Equal("read", mock.Instance.Read(in value));
        Assert.Equal(2, (int)value);
    }
}
