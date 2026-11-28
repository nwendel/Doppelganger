using Doppelganger.Tests.Contracts;

namespace Doppelganger.Tests;

public class EventTests
{
    [Fact]
    public void Event_EventHandler_GetsTheMockAsSender()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        object? sender = null;
        calculator.Calculated += (s, _) => sender = s;

        mock.Raise(x => x.Calculated += null, 1);

        Assert.Same(calculator, sender);
    }

    [Fact]
    public void Event_ExplicitSender_Throws()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;

        Assert.Throws<MockException>(() => mock.Raise(x => x.Calculated += null, calculator, 1));
    }

    [Fact]
    public void Event_WithoutSender_ReachesHandlers()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        string? logged = null;
        calculator.Logged += message => logged = message;

        mock.Raise(x => x.Logged += null, "hello");

        Assert.Equal("hello", logged);
    }

    [Fact]
    public void Event_UnsubscribedHandler_IsNotCalled()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        var calls = 0;
        EventHandler<int> handler = (_, _) => calls++;
        calculator.Calculated += handler;
        calculator.Calculated -= handler;

        mock.Raise(x => x.Calculated += null, 1);

        Assert.Equal(0, calls);
    }
}
