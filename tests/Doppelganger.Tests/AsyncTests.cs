using Doppelganger.Tests.Contracts;

namespace Doppelganger.Tests;

public class AsyncTests
{
    [Fact]
    public async Task Async_setup_takes_the_result()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        mock.Setup(b => b.AddAsync(1, 2).Returns(3));

        Assert.Equal(3, await calculator.AddAsync(1, 2));
    }

    [Fact]
    public async Task Async_throws_returns_a_faulted_task()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        mock.Setup(b => b.AddAsync(1, 2).Throws(new InvalidOperationException()));

        var task = calculator.AddAsync(1, 2);

        Assert.True(task.IsFaulted);
        await Assert.ThrowsAsync<InvalidOperationException>(() => task);
    }

    [Fact]
    public async Task Async_without_result()
    {
        var called = false;
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        mock.Setup(b => b.SaveAsync().Callback(() => called = true));

        await calculator.SaveAsync();

        Assert.True(called);
    }

    [Fact]
    public async Task ValueTask_setup_takes_the_result()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        mock.Setup(b => b.GetNameAsync().Returns("calc"));

        Assert.Equal("calc", await calculator.GetNameAsync());
    }

    [Fact]
    public async Task Loose_async_members_return_completed_tasks()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;

        await calculator.SaveAsync();
        Assert.Equal(0, await calculator.AddAsync(1, 2));
    }
}
