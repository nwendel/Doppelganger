using Doppelganger.Tests.Contracts;

namespace Doppelganger.Tests;

public class DelegateTests
{
    [Fact]
    public void Delegate_returns_per_argument()
    {
        var pdf = new Mock<IArtifactGenerator>().Instance;
        var mock = new Mock<ArtifactGeneratorResolver>();
        var resolve = mock.Instance;
        mock.Setup(x => x.Invoke(ArtifactType.Pdf).Returns(pdf));
        mock.Setup(x => x.Invoke(Any<ArtifactType>(t => t != ArtifactType.Pdf)).Throws<NotSupportedException>());

        Assert.Same(pdf, resolve(ArtifactType.Pdf));
        Assert.Throws<NotSupportedException>(() => resolve(ArtifactType.Word));
        mock.Verify(x => x.Invoke(ArtifactType.Pdf), Times.Once);
        mock.Verify(x => x.Invoke(Any<ArtifactType>()), Times.Exactly(2));
    }

    [Fact]
    public void Delegate_instance_can_be_passed_on()
    {
        var mock = new Mock<ArtifactGeneratorResolver>();
        ArtifactGeneratorResolver resolve = mock.Instance;

        Assert.Null(resolve(ArtifactType.Pdf));
        Assert.Null(resolve.Invoke(ArtifactType.Word));
        mock.Verify(x => x.Invoke(Any<ArtifactType>()), Times.Exactly(2));
    }

    [Fact]
    public void Strict_delegate_throws_without_a_setup()
    {
        var mock = new Mock<ArtifactGeneratorResolver>(MockBehavior.Strict);
        mock.Setup(x => x.Invoke(ArtifactType.Pdf).Returns(null));

        Assert.Null(mock.Instance(ArtifactType.Pdf));
        Assert.Throws<MockException>(() => mock.Instance(ArtifactType.Word));
    }

    [Fact]
    public void Generic_delegates()
    {
        var func = new Mock<Func<int, string>>();
        func.Setup(x => x.Invoke(Any<int>(i => i > 0)).ReturnsUsing(i => $"#{i}"));
        var factory = new Mock<Factory<List<int>>>();
        factory.Setup(x => x.Invoke("a").Callback(name => { }).Returns([1]));

        Assert.Equal("#3", func.Instance(3));
        Assert.Null(func.Instance(0));
        Assert.Equal([1], factory.Instance("a"));
        Assert.Empty(factory.Instance("b"));
    }

    [Fact]
    public void Delegate_with_out_and_ref_parameters()
    {
        var mock = new Mock<TryResolve>();
        var resolve = mock.Instance;
        var attempts = 0;
        mock.Setup(x => x.Invoke("a", out Out(1), ref Ref(Any<int>())).Callback((string key, out int value, ref int count) =>
        {
            value = 1;
            count++;
        }).Returns(true));

        Assert.True(resolve("a", out var value, ref attempts));
        Assert.Equal(1, value);
        Assert.Equal(1, attempts);
        Assert.False(resolve("b", out _, ref attempts));
    }
}
