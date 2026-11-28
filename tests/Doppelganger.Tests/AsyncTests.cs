using Doppelganger.Tests.Contracts;

namespace Doppelganger.Tests;

public class AsyncTests
{
    [Fact]
    public async Task Returns_AsyncMethod_TakesTheResult()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        mock.Setup(b => b.AddAsync(1, 2).Returns(3));

        Assert.Equal(3, await calculator.AddAsync(1, 2));
    }

    [Fact]
    public async Task Throws_AsyncMethod_ReturnsFaultedTask()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        mock.Setup(b => b.AddAsync(1, 2).Throws(new InvalidOperationException()));

        var task = calculator.AddAsync(1, 2);

        Assert.True(task.IsFaulted);
        await Assert.ThrowsAsync<InvalidOperationException>(() => task);
    }

    [Fact]
    public async Task Callback_AsyncMethodWithoutResult_Runs()
    {
        var called = false;
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        mock.Setup(b => b.SaveAsync().Callback(() => called = true));

        await calculator.SaveAsync();

        Assert.True(called);
    }

    [Fact]
    public async Task Returns_ValueTaskMethod_TakesTheResult()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        mock.Setup(b => b.GetNameAsync().Returns("calc"));

        Assert.Equal("calc", await calculator.GetNameAsync());
    }

    [Fact]
    public async Task Loose_AsyncMembersWithoutSetup_ReturnCompletedTasks()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;

        await calculator.SaveAsync();
        Assert.Equal(0, await calculator.AddAsync(1, 2));
    }
}
