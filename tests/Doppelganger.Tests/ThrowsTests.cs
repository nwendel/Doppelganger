using Doppelganger.Tests.Contracts;

namespace Doppelganger.Tests;

public class ThrowsTests
{
    [Fact]
    public void Throws_an_instance_throws_the_same_one_on_every_call()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        var error = new InvalidOperationException("same");
        mock.Setup(b => b.Clear().Throws(error));

        Assert.Same(error, Assert.Throws<InvalidOperationException>(calculator.Clear));
        Assert.Same(error, Assert.Throws<InvalidOperationException>(calculator.Clear));
    }

    [Fact]
    public void Throws_a_type_throws_a_new_one_on_every_call()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        mock.Setup(b => b.Add(1, 2).Throws<InvalidOperationException>());

        var first = Assert.Throws<InvalidOperationException>(() => calculator.Add(1, 2));
        var second = Assert.Throws<InvalidOperationException>(() => calculator.Add(1, 2));
        Assert.NotSame(first, second);
    }

    [Fact]
    public void ThrowsUsing_without_parameters_makes_a_new_exception_on_every_call()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        var count = 0;
        mock.Setup(b => b.Clear().ThrowsUsing(() => new InvalidOperationException($"call {++count}")));

        Assert.Equal("call 1", Assert.Throws<InvalidOperationException>(calculator.Clear).Message);
        Assert.Equal("call 2", Assert.Throws<InvalidOperationException>(calculator.Clear).Message);
    }

    [Fact]
    public void ThrowsUsing_takes_the_arguments_of_the_call()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        mock.Setup(b => b.Add(It.IsAny<int>(), It.IsAny<int>()).ThrowsUsing((a, b) => new ArgumentException($"{a}+{b}")));
        mock.Setup(b => b.TryParse(It.IsAny<string>(), out _).ThrowsUsing((string text, out int value) =>
        {
            value = 0;
            return new FormatException(text);
        }));

        Assert.Equal("1+2", Assert.Throws<ArgumentException>(() => calculator.Add(1, 2)).Message);
        Assert.Equal("x", Assert.Throws<FormatException>(() => calculator.TryParse("x", out _)).Message);
    }

    [Fact]
    public async Task Async_members_return_faulted_tasks()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        mock.Setup(b => b.AddAsync(1, 2).Throws<InvalidOperationException>());
        mock.Setup(b => b.SaveAsync().ThrowsUsing(() => new TimeoutException()));
        mock.Setup(b => b.GetNameAsync().ThrowsUsing(() => new FormatException()));
        mock.Setup(b => b.AddAsync(3, It.IsAny<int>()).ThrowsUsing((a, b) => new ArgumentException($"{a}+{b}")));

        var add = calculator.AddAsync(1, 2);
        var save = calculator.SaveAsync();
        var name = calculator.GetNameAsync();

        Assert.True(add.IsFaulted);
        Assert.True(save.IsFaulted);
        Assert.True(name.IsFaulted);
        await Assert.ThrowsAsync<InvalidOperationException>(() => add);
        await Assert.ThrowsAsync<TimeoutException>(() => save);
        await Assert.ThrowsAsync<FormatException>(name.AsTask);
        Assert.Equal("3+4", (await Assert.ThrowsAsync<ArgumentException>(() => calculator.AddAsync(3, 4))).Message);
    }

    [Fact]
    public void Properties_and_indexers_throw()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        mock.Setup(b => b.Name.Throws<InvalidOperationException>());
        mock.Setup(b => b.Name.Set(It.IsAny<string?>()).ThrowsUsing(value => new ArgumentException(value)));
        mock.Setup(b => b.Indexer(It.IsAny<int>()).ThrowsUsing(index => new ArgumentOutOfRangeException(nameof(index), index, "Out of range.")));
        mock.Setup(b => b.Indexer(1).Set(It.IsAny<int>()).ThrowsUsing((index, value) => new ArgumentException($"{index}={value}")));

        Assert.Throws<InvalidOperationException>(() => calculator.Name);
        Assert.Equal("a", Assert.Throws<ArgumentException>(() => calculator.Name = "a").Message);
        Assert.Equal(5, Assert.Throws<ArgumentOutOfRangeException>(() => calculator[5]).ActualValue);
        Assert.Equal("1=2", Assert.Throws<ArgumentException>(() => calculator[1] = 2).Message);
    }

    [Fact]
    public void Throws_applies_to_derived_generic_type_arguments()
    {
        var mock = new Mock<IConsents>();
        var consents = mock.Instance;
        mock.Setup(b => b.Get<ConsentTemplate>().Throws<InvalidOperationException>());
        mock.Setup(b => b.Save(It.IsAny<ConsentTemplate>()).ThrowsUsing(t => new ArgumentException(t.Name)));

        Assert.Throws<InvalidOperationException>(() => consents.Get<CustomConsentTemplate>());
        Assert.Equal("custom", Assert.Throws<ArgumentException>(() => consents.Save(new CustomConsentTemplate("custom"))).Message);
    }

    [Fact]
    public void Calls_that_throw_are_still_verified()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        mock.Setup(b => b.Add(It.IsAny<int>(), It.IsAny<int>()).Throws<InvalidOperationException>());

        Assert.Throws<InvalidOperationException>(() => calculator.Add(1, 2));

        mock.Verify(c => c.Add(1, 2), Times.Once);
    }
}
