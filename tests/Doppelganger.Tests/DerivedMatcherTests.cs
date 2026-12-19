using Doppelganger.Tests.Contracts;

namespace Doppelganger.Tests;

public class DerivedMatcherTests
{
    [Fact]
    public void Any_DerivedType_MatchesOnlyThatType()
    {
        var mock = new Mock<ICommandBus>();
        var bus = mock.Instance;
        var executed = new List<string>();
        mock.Setup(b => b.Execute(Any<LogBusinessEventCommand>(c => c.EventName == "saved")).Callback((BusinessCommand? c) => executed.Add(((LogBusinessEventCommand)c!).EventName)));

        bus.Execute(new LogBusinessEventCommand("saved"));
        bus.Execute(new LogBusinessEventCommand("deleted"));
        bus.Execute(new OtherCommand());
        bus.Execute(new BusinessCommand());

        Assert.Equal(["saved"], executed);
        mock.Verify(c => c.Execute(Any<LogBusinessEventCommand>(e => e.EventName == "saved")), t => t.Once);
        mock.Verify(c => c.Execute(Any<LogBusinessEventCommand>()), t => t.Exactly(2));
        mock.Verify(c => c.Execute(Any<OtherCommand>()), t => t.Once);
        mock.Verify(c => c.Execute(Any<BusinessCommand?>()), t => t.Exactly(4));
    }

    [Fact]
    public void Setup_ParameterTypeValuesAndMatchers_StillMatch()
    {
        var mock = new Mock<ICommandBus>();
        var bus = mock.Instance;
        var command = new OtherCommand();
        mock.Setup(b => b.Send(command).Returns(true));
        mock.Setup(b => b.Send(Any<BusinessCommand>(c => c is LogBusinessEventCommand), "audit").Returns(true));

        Assert.True(bus.Send(command));
        Assert.False(bus.Send(command, "audit"));
        Assert.True(bus.Send(new LogBusinessEventCommand("x"), "audit"));

        bus.Execute(null);
        mock.Verify(c => c.Execute(null), t => t.Once);
    }

    [Fact]
    public void Any_DerivedTypeWithSealedPlainValues_Mixes()
    {
        var mock = new Mock<ICommandBus>();
        var bus = mock.Instance;
        mock.Setup(b => b.Send(Any<LogBusinessEventCommand>(), "audit").Returns(true));

        Assert.True(bus.Send(new LogBusinessEventCommand("x"), "audit"));
        Assert.False(bus.Send(new LogBusinessEventCommand("x")));
        Assert.False(bus.Send(new OtherCommand(), "audit"));
    }

    [Fact]
    public void Any_DerivedTypeOnGenericMethod_InfersTheTypeArgument()
    {
        var mock = new Mock<ICommandBus>();
        var bus = mock.Instance;
        mock.Setup(b => b.Query(Any<CountQuery>(q => q.Name == "orders")).Returns(5));
        mock.Setup(b => b.Query(Any<NameQuery>()).ReturnsUsing((IQuery<string> query) => $"name {((NameQuery)query).Id}"));

        Assert.Equal(5, bus.Query(new CountQuery("orders")));
        Assert.Equal(0, bus.Query(new CountQuery("other")));
        Assert.Equal("name 3", bus.Query(new NameQuery(3)));
        mock.Verify(c => c.Query(Any<CountQuery>()), t => t.Exactly(2));
        mock.Verify(c => c.Query<int>(Any<IQuery<int>>()), t => t.Exactly(2));
    }
}
