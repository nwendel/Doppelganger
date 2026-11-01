using Doppelganger.Tests.Contracts;

namespace Doppelganger.Tests;

public class StrictTests
{
    [Fact]
    public void Call_without_setup_throws()
    {
        var mock = new Mock<ICalculator>(MockBehavior.Strict);
        var calculator = mock.Instance;

        var exception = Assert.Throws<MockException>(() => calculator.Add(1, 2));
        Assert.Equal("ICalculator.Add(1, 2) was called on a strict mock, but has no setup.", exception.Message);
    }

    [Fact]
    public void Void_setup_without_response_allows_the_call()
    {
        var mock = new Mock<ICalculator>(MockBehavior.Strict);
        var calculator = mock.Instance;
        mock.Setup(b => b.Clear());

        calculator.Clear();
    }

    [Fact]
    public void Setters_need_a_setup()
    {
        var mock = new Mock<ICalculator>(MockBehavior.Strict);
        var calculator = mock.Instance;

        Assert.Throws<MockException>(() => calculator.Name = "a");

        mock.Setup(b => b.Name.Set(It.IsAny<string?>()));
        calculator.Name = "a";
    }

    [Fact]
    public void Events_work_without_setup()
    {
        var mock = new Mock<ICalculator>(MockBehavior.Strict);
        var calculator = mock.Instance;
        var raised = 0;

        calculator.Calculated += (_, value) => raised = value;
        mock.Raise(x => x.Calculated += null, 3);

        Assert.Equal(3, raised);
    }
}
