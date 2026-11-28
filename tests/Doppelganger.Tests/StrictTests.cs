using Doppelganger.Tests.Contracts;

namespace Doppelganger.Tests;

public class StrictTests
{
    [Fact]
    public void Strict_CallWithoutSetup_Throws()
    {
        var mock = new Mock<ICalculator>(MockBehavior.Strict);
        var calculator = mock.Instance;

        var exception = Assert.Throws<MockException>(() => calculator.Add(1, 2));
        Assert.Equal("ICalculator.Add(1, 2) was called on a strict mock, but has no setup.", exception.Message);
    }

    [Fact]
    public void Strict_VoidSetupWithoutResponse_AllowsTheCall()
    {
        var mock = new Mock<ICalculator>(MockBehavior.Strict);
        var calculator = mock.Instance;
        mock.Setup(b => b.Clear());

        calculator.Clear();
    }

    [Fact]
    public void Strict_SetterWithoutSetup_Throws()
    {
        var mock = new Mock<ICalculator>(MockBehavior.Strict);
        var calculator = mock.Instance;

        Assert.Throws<MockException>(() => calculator.Name = "a");

        mock.Setup(b => b.Name.Set(Any<string?>()));
        calculator.Name = "a";
    }

    [Fact]
    public void Strict_EventsWithoutSetup_Work()
    {
        var mock = new Mock<ICalculator>(MockBehavior.Strict);
        var calculator = mock.Instance;
        var raised = 0;

        calculator.Calculated += (_, value) => raised = value;
        mock.Raise(x => x.Calculated += null, 3);

        Assert.Equal(3, raised);
    }
}
