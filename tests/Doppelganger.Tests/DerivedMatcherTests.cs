using Doppelganger.Tests.Contracts;

namespace Doppelganger.Tests;

public class DerivedMatcherTests
{
    [Fact]
    public void Matcher_of_a_derived_type_matches_only_that_type()
    {
        var mock = new Mock<ICommandBus>();
        var bus = mock.Instance;
        var executed = new List<string>();
        mock.Setup(b => b.Execute(It.Is<LogBusinessEventCommand>(c => c.EventName == "saved")).Callback((BusinessCommand? c) => executed.Add(((LogBusinessEventCommand)c!).EventName)));

        bus.Execute(new LogBusinessEventCommand("saved"));
        bus.Execute(new LogBusinessEventCommand("deleted"));
        bus.Execute(new OtherCommand());
        bus.Execute(new BusinessCommand());

        Assert.Equal(["saved"], executed);
        mock.Verify(c => c.Execute(It.Is<LogBusinessEventCommand>(e => e.EventName == "saved")), Times.Once);
        mock.Verify(c => c.Execute(It.IsAny<LogBusinessEventCommand>()), Times.Exactly(2));
        mock.Verify(c => c.Execute(It.IsAny<OtherCommand>()), Times.Once);
        mock.Verify(c => c.Execute(It.IsAny<BusinessCommand?>()), Times.Exactly(4));
    }

    [Fact]
    public void Plain_values_and_matchers_of_the_parameter_type_still_work()
    {
        var mock = new Mock<ICommandBus>();
        var bus = mock.Instance;
        var command = new OtherCommand();
        mock.Setup(b => b.Send(command).Returns(true));
        mock.Setup(b => b.Send(It.Is<BusinessCommand>(c => c is LogBusinessEventCommand), "audit").Returns(true));

        Assert.True(bus.Send(command));
        Assert.False(bus.Send(command, "audit"));
        Assert.True(bus.Send(new LogBusinessEventCommand("x"), "audit"));

        bus.Execute(null);
        mock.Verify(c => c.Execute(null), Times.Once);
    }

    [Fact]
    public void Matcher_of_a_derived_type_mixes_with_plain_values_of_sealed_types()
    {
        var mock = new Mock<ICommandBus>();
        var bus = mock.Instance;
        mock.Setup(b => b.Send(It.IsAny<LogBusinessEventCommand>(), "audit").Returns(true));

        Assert.True(bus.Send(new LogBusinessEventCommand("x"), "audit"));
        Assert.False(bus.Send(new LogBusinessEventCommand("x")));
        Assert.False(bus.Send(new OtherCommand(), "audit"));
    }

    [Fact]
    public void Generic_method_infers_its_type_argument_from_a_matcher_of_a_derived_type()
    {
        var mock = new Mock<ICommandBus>();
        var bus = mock.Instance;
        mock.Setup(b => b.Query(It.Is<CountQuery>(q => q.Name == "orders")).Returns(5));
        mock.Setup(b => b.Query(It.IsAny<NameQuery>()).ReturnsUsing((IQuery<string> query) => $"name {((NameQuery)query).Id}"));

        Assert.Equal(5, bus.Query(new CountQuery("orders")));
        Assert.Equal(0, bus.Query(new CountQuery("other")));
        Assert.Equal("name 3", bus.Query(new NameQuery(3)));
        mock.Verify(c => c.Query(It.IsAny<CountQuery>()), Times.Exactly(2));
        mock.Verify(c => c.Query<int>(It.IsAny<IQuery<int>>()), Times.Exactly(2));
    }
}
