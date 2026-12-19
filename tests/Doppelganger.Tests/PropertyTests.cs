using Doppelganger.Tests.Contracts;

namespace Doppelganger.Tests;

public class PropertyTests
{
    [Fact]
    public void Loose_Property_RemembersValue()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;

        calculator.Name = "calc";

        Assert.Equal("calc", calculator.Name);
    }

    [Fact]
    public void Setup_Getter_WinsOverRememberedValue()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        mock.Setup(b => b.Name.Returns("setup"));

        calculator.Name = "set";

        Assert.Equal("setup", calculator.Name);
    }

    [Fact]
    public void Setup_Indexer_ReturnsPerKey()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        mock.Setup(b => b.Indexer(1).Returns(10));

        Assert.Equal(10, calculator[1]);
        Assert.Equal(0, calculator[2]);
    }

    [Fact]
    public void Verify_Setter_ChecksAssignedValue()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;

        calculator.Name = "a";

        mock.Verify(c => c.Name.Set("a"), t => t.Once);
        mock.Verify(c => c.Name.Set(Any<string?>()), t => t.Once);
        Assert.Throws<MockException>(() => mock.Verify(c => c.Name.Set("b"), t => t.Once));
    }

    [Fact]
    public void Verify_IndexerSetter_ChecksKeyAndValue()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;

        calculator[1] = 5;

        mock.Verify(c => c.Indexer(1).Set(5), t => t.Once);
        mock.Verify(c => c.Indexer(1).Set(Any<int>()), t => t.Once);
        mock.Verify(c => c.Indexer(Any<int>()).Set(5), t => t.Once);
        mock.Verify(c => c.Indexer(2).Set(Any<int>()), t => t.Never);
    }
}
