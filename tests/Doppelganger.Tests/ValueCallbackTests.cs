using Doppelganger.Tests.Contracts;

namespace Doppelganger.Tests;

public class ValueCallbackTests
{
    [Fact]
    public async Task Callback_without_a_response_returns_the_default()
    {
        var mock = new Mock<IAccountService>();
        var world = new Mock<IRealWorld>();
        var names = new List<string?>();
        mock.Setup(b => b.Authenticate(It.IsAny<string[]>()).Callback(n => names.AddRange(n)));
        world.Setup(b => b.Users().Callback(() => names.Add("users")));
        world.Setup(b => b.LookUpNameAsync(It.IsAny<int>()).Callback(id => names.Add($"{id}")));

        Assert.False(mock.Instance.Authenticate("a", "b"));
        Assert.Empty(world.Instance.Users());
        Assert.Null(await world.Instance.LookUpNameAsync(7));
        Assert.Equal(["a", "b", "users", "7"], names);
    }

    [Fact]
    public void Callback_then_Returns()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        var seen = new List<int>();
        mock.Setup(b => b.Add(It.IsAny<int>(), It.IsAny<int>()).Callback((a, b) => seen.Add(a + b)).Returns(10));

        Assert.Equal(10, calculator.Add(1, 2));
        Assert.Equal(10, calculator.Add(3, 4));
        Assert.Equal([3, 7], seen);
    }

    [Fact]
    public void Callback_then_ReturnsUsing()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        var order = new List<string>();
        mock.Setup(b => b.Add(It.IsAny<int>(), It.IsAny<int>())
            .Callback((a, b) => order.Add("callback"))
            .ReturnsUsing((a, b) =>
            {
                order.Add("result");
                return a * b;
            }));

        Assert.Equal(12, calculator.Add(3, 4));
        Assert.Equal(["callback", "result"], order);
    }

    [Fact]
    public async Task Callback_then_Throws_still_runs_the_callback()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        var calls = 0;
        mock.Setup(b => b.Add(1, 2).Callback((a, b) => calls++).Throws<InvalidOperationException>());
        mock.Setup(b => b.AddAsync(1, 2).Callback((a, b) => calls++).ThrowsUsing((a, b) => new ArgumentException($"{a}+{b}")));

        Assert.Throws<InvalidOperationException>(() => calculator.Add(1, 2));
        var task = calculator.AddAsync(1, 2);
        Assert.True(task.IsFaulted);
        Assert.Equal("1+2", (await Assert.ThrowsAsync<ArgumentException>(() => task)).Message);
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task Callback_on_an_async_member_then_Returns()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        var seen = 0;
        mock.Setup(b => b.AddAsync(It.IsAny<int>(), It.IsAny<int>()).Callback((a, b) => seen = a).Returns(5));

        Assert.Equal(5, await calculator.AddAsync(9, 1));
        Assert.Equal(9, seen);
    }

    [Fact]
    public void Callback_with_out_and_ref_parameters()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        mock.Setup(b => b.TryParse(It.IsAny<string>(), out _).Callback((string text, out int value) => value = text.Length));
        mock.Setup(b => b.Accumulate(ref It.Ref(It.IsAny<int>()), It.IsAny<int>()).Callback((ref int total, int value) => total += value).Returns(true));

        Assert.False(calculator.TryParse("abc", out var length));
        Assert.Equal(3, length);
        var total = 1;
        Assert.True(calculator.Accumulate(ref total, 2));
        Assert.Equal(3, total);
    }

    [Fact]
    public void Calls_with_a_callback_are_still_verified()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        mock.Setup(b => b.Add(It.IsAny<int>(), It.IsAny<int>()).Callback((a, b) => { }));

        calculator.Add(1, 2);

        mock.Verify(c => c.Add(1, 2), Times.Once);
    }

    [Fact]
    public void ThrowsUsing_without_parameters_works_for_members_with_parameters()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        mock.Setup(b => b.Add(It.IsAny<int>(), It.IsAny<int>()).ThrowsUsing(() => new InvalidOperationException("any")));
        mock.Setup(b => b.Indexer(It.IsAny<int>()).ThrowsUsing(() => new InvalidOperationException("indexer")));

        Assert.Equal("any", Assert.Throws<InvalidOperationException>(() => calculator.Add(1, 2)).Message);
        Assert.Equal("indexer", Assert.Throws<InvalidOperationException>(() => calculator[1]).Message);
    }
}
