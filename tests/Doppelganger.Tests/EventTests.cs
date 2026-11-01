using Doppelganger.Tests.Contracts;

namespace Doppelganger.Tests;

public class EventTests
{
    [Fact]
    public void Raising_passes_the_mock_as_sender()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        object? sender = null;
        calculator.Calculated += (s, _) => sender = s;

        mock.Raise(x => x.Calculated += null, 1);

        Assert.Same(calculator, sender);
    }

    [Fact]
    public void Raising_rejects_an_explicit_sender()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;

        Assert.Throws<MockException>(() => mock.Raise(x => x.Calculated += null, calculator, 1));
    }

    [Fact]
    public void Raising_an_event_without_sender()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        string? logged = null;
        calculator.Logged += message => logged = message;

        mock.Raise(x => x.Logged += null, "hello");

        Assert.Equal("hello", logged);
    }

    [Fact]
    public void Unsubscribed_handlers_are_not_called()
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
