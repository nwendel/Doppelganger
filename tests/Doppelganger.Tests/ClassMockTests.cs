using Doppelganger.Tests.Contracts;

namespace Doppelganger.Tests;

public class ClassMockTests
{
    private readonly Mock<Shape> _shape = new(x => x.New("square"));

    [Fact]
    public void Abstract_class_is_created_with_constructor_arguments()
    {
        var shape = new Mock<Shape>(x => x.New("circle"));
        shape.Setup(b => b.Area().Returns(3.5));

        Assert.Equal("circle", shape.Instance.Name);
        Assert.Equal(3.5, shape.Instance.Area());
    }

    [Fact]
    public void Target_typed_field_with_constructor_arguments()
    {
        _shape.Setup(b => b.Area().Returns(4));

        Assert.Equal("square", _shape.Instance.Name);
        Assert.Equal(4, _shape.Instance.Area());
    }

    [Fact]
    public void Non_virtual_members_run_real_code_that_calls_the_mock()
    {
        _shape.Setup(b => b.Area().Returns(2));

        Assert.Equal("square: 2", _shape.Instance.Summary());
        _shape.Verify(c => c.Area(), Times.Once);
    }

    [Fact]
    public void Loose_virtual_members_without_setup_return_defaults_rather_than_calling_the_base()
    {
        var counter = new Mock<Counter>(x => x.New());

        Assert.Null(_shape.Instance.Describe());
        Assert.Equal(0, counter.Instance.Next(5));
        Assert.Equal(0, counter.Instance.NextTen());
    }

    [Fact]
    public void Protected_abstract_members_return_defaults()
        => Assert.Equal(0, _shape.Instance.SeedValue());

    [Fact]
    public void Parameterless_constructor_is_named_with_New()
    {
        var counter = new Mock<Counter>(x => x.New());
        counter.Setup(b => b.Next(1).Returns(7));

        Assert.Equal(0, counter.Instance.Start);
        Assert.Equal(70, counter.Instance.NextTen());
    }

    [Fact]
    public void Overloaded_constructors_with_default_and_params_arguments()
    {
        var defaults = new Mock<Counter>(x => x.New(5));
        var all = new Mock<Counter>(x => x.New(5, 2, "a", "b"));
        var named = new Mock<Counter>(x => x.New("named"), MockBehavior.Strict);

        Assert.Equal((5, 1), (defaults.Instance.Start, defaults.Instance.Step));
        Assert.Empty(defaults.Instance.Tags);
        Assert.Equal((5, 2), (all.Instance.Start, all.Instance.Step));
        Assert.Equal(["a", "b"], all.Instance.Tags);
        Assert.Equal("named", named.Instance.Name);
    }

    [Fact]
    public void Strict_class_mock_throws_for_virtual_members_without_setup()
    {
        var counter = new Mock<Counter>(x => x.New(), MockBehavior.Strict);

        var exception = Assert.Throws<MockException>(() => counter.Instance.NextTen());
        Assert.Equal("Counter.Next(1) was called on a strict mock, but has no setup.", exception.Message);

        counter.Setup(b => b.Next(Any<int>()).ReturnsUsing(by => by + 1));
        Assert.Equal(20, counter.Instance.NextTen());
        Assert.Equal("Counter from 0", counter.Instance.ToString());
    }

    [Fact]
    public void Verify_and_verify_no_other_calls()
    {
        var counter = new Mock<Counter>(x => x.New());

        counter.Instance.Next(1);
        counter.Instance.Reset();

        counter.Verify(c => c.Next(1), Times.Once);
        counter.Verify(c => c.Next(2), Times.Never);
        Assert.Throws<MockException>(() => counter.VerifyNoOtherCalls());
        counter.Verify(c => c.Reset(), Times.Once);
        counter.VerifyNoOtherCalls();
    }

    [Fact]
    public void Generic_virtual_methods()
    {
        var counter = new Mock<Counter>(x => x.New());
        counter.Setup(b => b.Echo("a").Returns("b"));

        Assert.Equal("b", counter.Instance.Echo("a"));
        Assert.Equal(0, counter.Instance.Echo(5));
    }

    [Fact]
    public void Virtual_properties_and_indexers()
    {
        var counter = new Mock<Counter>(x => x.New());

        counter.Instance.Label = "remembered";
        Assert.Equal("remembered", counter.Instance.Label);
        counter.Verify(c => c.Label.Set("remembered"), Times.Once);

        counter.Setup(b => b.Label.Returns("set up"));
        counter.Setup(b => b.Indexer(2).Returns(20));
        Assert.Equal("set up", counter.Instance.Label);
        Assert.Equal(20, counter.Instance[2]);
        Assert.Equal(0, counter.Instance[3]);
    }

    [Fact]
    public void Virtual_events()
    {
        var counter = new Mock<Counter>(x => x.New());
        var counted = 0;
        counter.Instance.Counted += (_, value) => counted = value;

        counter.Raise(x => x.Counted += null, 3);

        Assert.Equal(3, counted);
    }

    [Fact]
    public void Equals_and_GetHashCode_keep_the_class_implementation()
    {
        var counter = new Mock<Counter>(x => x.New());

        Assert.Equal(counter.Instance, counter.Instance);
        Assert.Equal(counter.Instance.GetHashCode(), counter.Instance.GetHashCode());
        counter.VerifyNoOtherCalls();
    }

    [Fact]
    public void Virtual_calls_from_the_base_constructor_go_through_the_mock()
    {
        var loose = new Mock<Greeter>(x => x.New("Ada"));

        Assert.Null(loose.Instance.Greeting);
        loose.Verify(c => c.Hello("Ada"), Times.Once);

        var exception = Assert.Throws<MockException>(() => new Mock<Greeter>(x => x.New("Ada"), MockBehavior.Strict));
        Assert.Equal("Greeter.Hello(\"Ada\") was called on a strict mock, but has no setup.", exception.Message);
    }
}
