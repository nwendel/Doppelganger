using Doppelganger.Tests.Contracts;

namespace Doppelganger.Tests;

public class ClassMockTests
{
    private readonly Mock<Shape> _shape = new(x => x.New("square"));

    [Fact]
    public void New_AbstractClassWithConstructorArguments_IsCreated()
    {
        var shape = new Mock<Shape>(x => x.New("circle"));
        shape.Setup(b => b.Area().Returns(3.5));

        Assert.Equal("circle", shape.Instance.Name);
        Assert.Equal(3.5, shape.Instance.Area());
    }

    [Fact]
    public void New_TargetTypedFieldWithConstructorArguments_IsCreated()
    {
        _shape.Setup(b => b.Area().Returns(4));

        Assert.Equal("square", _shape.Instance.Name);
        Assert.Equal(4, _shape.Instance.Area());
    }

    [Fact]
    public void Instance_NonVirtualMembers_RunRealCodeThatCallsTheMock()
    {
        _shape.Setup(b => b.Area().Returns(2));

        Assert.Equal("square: 2", _shape.Instance.Summary());
        _shape.Verify(c => c.Area(), t => t.Once);
    }

    [Fact]
    public void Loose_VirtualMembersWithoutSetup_ReturnDefaultsNotTheBase()
    {
        var counter = new Mock<Counter>(x => x.New());

        Assert.Null(_shape.Instance.Describe());
        Assert.Equal(0, counter.Instance.Next(5));
        Assert.Equal(0, counter.Instance.NextTen());
    }

    [Fact]
    public void Loose_ProtectedAbstractMembers_ReturnDefaults()
        => Assert.Equal(0, _shape.Instance.SeedValue());

    [Fact]
    public void New_ParameterlessConstructor_IsNamedWithNew()
    {
        var counter = new Mock<Counter>(x => x.New());
        counter.Setup(b => b.Next(1).Returns(7));

        Assert.Equal(0, counter.Instance.Start);
        Assert.Equal(70, counter.Instance.NextTen());
    }

    [Fact]
    public void New_OverloadedConstructorsWithDefaultAndParams_PassTheArguments()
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
    public void Strict_VirtualMembersWithoutSetup_Throw()
    {
        var counter = new Mock<Counter>(x => x.New(), MockBehavior.Strict);

        var exception = Assert.Throws<MockException>(() => counter.Instance.NextTen());
        Assert.Equal("Counter.Next(1) was called on a strict mock, but has no setup.", exception.Message);

        counter.Setup(b => b.Next(Any<int>()).ReturnsUsing(by => by + 1));
        Assert.Equal(20, counter.Instance.NextTen());
        Assert.Equal("Counter from 0", counter.Instance.ToString());
    }

    [Fact]
    public void Verify_ClassMock_CountsCallsAndVerifiesNoOtherCalls()
    {
        var counter = new Mock<Counter>(x => x.New());

        counter.Instance.Next(1);
        counter.Instance.Reset();

        counter.Verify(c => c.Next(1), t => t.Once);
        counter.Verify(c => c.Next(2), t => t.Never);
        Assert.Throws<MockException>(() => counter.VerifyNoOtherCalls());
        counter.Verify(c => c.Reset(), t => t.Once);
        counter.VerifyNoOtherCalls();
    }

    [Fact]
    public void Setup_GenericVirtualMethods_Apply()
    {
        var counter = new Mock<Counter>(x => x.New());
        counter.Setup(b => b.Echo("a").Returns("b"));

        Assert.Equal("b", counter.Instance.Echo("a"));
        Assert.Equal(0, counter.Instance.Echo(5));
    }

    [Fact]
    public void Setup_VirtualPropertiesAndIndexers_Apply()
    {
        var counter = new Mock<Counter>(x => x.New());

        counter.Instance.Label = "remembered";
        Assert.Equal("remembered", counter.Instance.Label);
        counter.Verify(c => c.Label.Set("remembered"), t => t.Once);

        counter.Setup(b => b.Label.Returns("set up"));
        counter.Setup(b => b.Indexer(2).Returns(20));
        Assert.Equal("set up", counter.Instance.Label);
        Assert.Equal(20, counter.Instance[2]);
        Assert.Equal(0, counter.Instance[3]);
    }

    [Fact]
    public void Event_Virtual_ReachesHandlers()
    {
        var counter = new Mock<Counter>(x => x.New());
        var counted = 0;
        counter.Instance.Counted += (_, value) => counted = value;

        counter.Raise(x => x.Counted += null, 3);

        Assert.Equal(3, counted);
    }

    [Fact]
    public void Instance_EqualsAndGetHashCode_KeepTheClassImplementation()
    {
        var counter = new Mock<Counter>(x => x.New());

        Assert.Equal(counter.Instance, counter.Instance);
        Assert.Equal(counter.Instance.GetHashCode(), counter.Instance.GetHashCode());
        counter.VerifyNoOtherCalls();
    }

    [Fact]
    public void New_VirtualCallsFromBaseConstructor_GoThroughTheMock()
    {
        var loose = new Mock<Greeter>(x => x.New("Ada"));

        Assert.Null(loose.Instance.Greeting);
        loose.Verify(c => c.Hello("Ada"), t => t.Once);

        var exception = Assert.Throws<MockException>(() => new Mock<Greeter>(x => x.New("Ada"), MockBehavior.Strict));
        Assert.Equal("Greeter.Hello(\"Ada\") was called on a strict mock, but has no setup.", exception.Message);
    }
}
