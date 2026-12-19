using Doppelganger.Tests.Contracts;

namespace Doppelganger.Tests;

public class CountedSetupTests
{
    [Fact]
    public void Returns_Counted_ThenReturnsAnswersTheRest()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        mock.Setup(b => b
            .Add(1, 2)
            .Returns(503, t => t.Exactly(3))
            .ThenReturns(200));

        Assert.Equal([503, 503, 503, 200, 200], Enumerable.Range(0, 5).Select(_ => calculator.Add(1, 2)));
    }

    [Fact]
    public void Returns_CountedChain_AnswersInOrder()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        var count = 0;
        mock.Setup(b => b
            .Add(Any<int>(), Any<int>())
            .Returns(1, t => t.Once)
            .ThenThrows<InvalidOperationException>(t => t.Once)
            .ThenReturnsUsing((a, b) => a + b + ++count, t => t.Exactly(2))
            .ThenThrowsUsing(() => new TimeoutException()));

        Assert.Equal(1, calculator.Add(1, 2));
        Assert.Throws<InvalidOperationException>(() => calculator.Add(1, 2));
        Assert.Equal(4, calculator.Add(1, 2));
        Assert.Equal(5, calculator.Add(1, 2));
        Assert.Throws<TimeoutException>(() => calculator.Add(1, 2));
        Assert.Throws<TimeoutException>(() => calculator.Add(1, 2));
    }

    [Fact]
    public void Returns_UsedUp_FallsThroughToEarlierSetup()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        mock.Setup(b => b
            .Add(1, 2)
            .Returns(3));
        mock.Setup(b => b
            .Add(1, 2)
            .Returns(0, t => t.Once));

        Assert.Equal([0, 3, 3], Enumerable.Range(0, 3).Select(_ => calculator.Add(1, 2)));
    }

    [Fact]
    public void Returns_UsedUpOnLooseMock_ReturnsDefault()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        mock.Setup(b => b
            .Add(1, 2)
            .Returns(3, t => t.Exactly(2)));

        Assert.Equal([3, 3, 0], Enumerable.Range(0, 3).Select(_ => calculator.Add(1, 2)));
    }

    [Fact]
    public void Returns_UsedUpOnStrictMock_Throws()
    {
        var mock = new Mock<ICalculator>(MockBehavior.Strict);
        var calculator = mock.Instance;
        mock.Setup(b => b
            .Add(1, 2)
            .Returns(3, t => t.Once));

        Assert.Equal(3, calculator.Add(1, 2));
        var exception = Assert.Throws<MockException>(() => calculator.Add(1, 2));
        Assert.Equal("ICalculator.Add(1, 2) was called on a strict mock, but its counted setups are used up.", exception.Message);
    }

    [Fact]
    public void Returns_CountedZero_Throws()
    {
        var mock = new Mock<ICalculator>();

        var exception = Assert.Throws<MockException>(() => mock.Setup(b => b
            .Add(1, 2)
            .Returns(3, t => t.Exactly(0))));
        Assert.Equal("A setup step is counted once or an exact number of times, at least one, not exactly 0 times.", exception.Message);
    }

    [Fact]
    public void Callback_BeforeCountedResponses_RunsOnEveryAnsweredCall()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        var calls = 0;
        mock.Setup(b => b
            .Add(1, 2)
            .Callback((_, _) => calls++)
            .Returns(1, t => t.Once)
            .ThenReturns(2, t => t.Once));

        calculator.Add(1, 2);
        calculator.Add(1, 2);
        calculator.Add(1, 2);

        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task Returns_CountedAsync_FaultsThenReturns()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        mock.Setup(b => b
            .AddAsync(1, 2)
            .Throws(new TimeoutException(), t => t.Once)
            .ThenReturns(3));

        await Assert.ThrowsAsync<TimeoutException>(() => calculator.AddAsync(1, 2));
        Assert.Equal(3, await calculator.AddAsync(1, 2));
    }

    [Fact]
    public void Returns_CountedProperty_ThenReturnsAnswersTheRest()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        mock.Setup(b => b
            .Name
            .Returns("first", t => t.Once)
            .ThenReturns("rest"));

        Assert.Equal("first", calculator.Name);
        Assert.Equal("rest", calculator.Name);
        Assert.Equal("rest", calculator.Name);
    }

    [Fact]
    public void Times_VoidChain_AnswersInOrder()
    {
        var mock = new Mock<ICalculator>(MockBehavior.Strict);
        var calculator = mock.Instance;
        mock.Setup(b => b
            .Clear()
            .Times(t => t.Once)
            .ThenThrows<InvalidOperationException>(t => t.Once)
            .ThenTimes(t => t.Exactly(2)));

        calculator.Clear();
        Assert.Throws<InvalidOperationException>(calculator.Clear);
        calculator.Clear();
        calculator.Clear();
        Assert.Throws<MockException>(calculator.Clear);
    }

    [Fact]
    public void Throws_CountedVoidUsedUp_FallsThroughToDoingNothing()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        mock.Setup(b => b
            .Clear()
            .Throws<InvalidOperationException>(t => t.Exactly(2)));

        Assert.Throws<InvalidOperationException>(calculator.Clear);
        Assert.Throws<InvalidOperationException>(calculator.Clear);
        calculator.Clear();
    }

    [Fact]
    public void Callback_CountedVoid_ThenCallbackAnswersTheRest()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        var calls = new List<string>();
        mock.Setup(b => b
            .Clear()
            .Callback(() => calls.Add("first"), t => t.Once)
            .ThenCallback(() => calls.Add("rest")));

        calculator.Clear();
        calculator.Clear();
        calculator.Clear();

        Assert.Equal(["first", "rest", "rest"], calls);
    }

    [Fact]
    public void Throws_CountedSetter_ThenTimesAllowsTheRest()
    {
        var mock = new Mock<ICalculator>(MockBehavior.Strict);
        var calculator = mock.Instance;
        mock.Setup(b => b
            .Name
            .Set("a")
            .Throws<InvalidOperationException>(t => t.Once)
            .ThenTimes(t => t.Once));

        Assert.Throws<InvalidOperationException>(() => calculator.Name = "a");
        calculator.Name = "a";
        Assert.Throws<MockException>(() => calculator.Name = "a");
    }

    [Fact]
    public async Task Throws_CountedAsyncVoid_FaultsThenCompletes()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        mock.Setup(b => b
            .SaveAsync()
            .ThrowsUsing(() => new TimeoutException(), t => t.Once)
            .ThenTimes(t => t.Once));

        await Assert.ThrowsAsync<TimeoutException>(calculator.SaveAsync);
        await calculator.SaveAsync();
    }

    [Fact]
    public void Verify_AtLeastAndAtMost_CountRanges()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;

        calculator.Clear();
        calculator.Clear();

        mock.Verify(c => c.Clear(), t => t.AtLeast(2));
        mock.Verify(c => c.Clear(), t => t.AtMost(2));
        var exception = Assert.Throws<MockException>(() => mock.Verify(c => c.Clear(), t => t.AtLeast(3)));
        Assert.StartsWith("Expected ICalculator.Clear() to be called at least 3 times, but it was called 2 times.", exception.Message, StringComparison.Ordinal);
    }
}
