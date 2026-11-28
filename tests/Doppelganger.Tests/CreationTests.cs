using Doppelganger.Tests.Contracts;

namespace Doppelganger.Tests;

public class CreationTests
{
    private readonly Mock<ICreatedService> _field = new();

    [Fact]
    public void New_Interface_CreatesMock()
    {
        var mock = new Mock<ICreatedService>(MockBehavior.Strict);
        mock.Setup(b => b.Name().Returns("explicit"));

        Assert.Equal("explicit", mock.Instance.Name());
        Assert.Throws<MockException>(() => mock.Instance.Count());
    }

    [Fact]
    public void New_TargetTyped_CreatesMock()
    {
        Mock<ICreatedService> local = new();
        local.Setup(b => b.Count().Returns(2));
        _field.Setup(b => b.Count().Returns(3));

        Assert.Equal(2, local.Instance.Count());
        Assert.Equal(3, _field.Instance.Count());
        Assert.Null(_field.Instance.Name());
    }

    [Fact]
    public void New_Delegate_CreatesMock()
    {
        var mock = new Mock<Func<string, int>>();
        mock.Setup(x => x.Invoke("a").Returns(1));

        Assert.Equal(1, mock.Instance("a"));
    }
}
