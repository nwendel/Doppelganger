using Doppelganger.Tests.Contracts;

namespace Doppelganger.Tests;

public class SetupTests
{
    [Fact]
    public void Mock_only_shows_mock_members()
    {
        var members = typeof(Mock<ICalculator>)
            .GetMembers(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.DeclaredOnly)
            .Where(static m => m is not System.Reflection.MethodInfo { IsSpecialName: true } and not System.Reflection.ConstructorInfo)
            .Where(static m => m.GetCustomAttributes(typeof(System.ComponentModel.EditorBrowsableAttribute), false).Length == 0)
            .Select(static m => m.Name)
            .Distinct()
            .Order();

        Assert.Equal(["Instance", "Raise", "Setup", "Verify", "VerifyNoOtherCalls"], members);
    }

    [Fact]
    public void Returns_value_for_matching_arguments()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        mock.Setup(b => b.Add(1, 2).Returns(3));

        Assert.Equal(3, calculator.Add(1, 2));
        Assert.Equal(0, calculator.Add(2, 2));
    }

    [Fact]
    public void Arguments_can_come_from_variables()
    {
        var (first, second) = (1, 2);
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        mock.Setup(b => b.Add(first, second + 1).Returns(4));

        Assert.Equal(4, calculator.Add(1, 3));
    }

    [Fact]
    public void Matches_with_matchers()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        mock.Setup(b => b.Add(Any<int>(), Any<int>(v => v > 10)).Returns(100));

        Assert.Equal(100, calculator.Add(5, 11));
        Assert.Equal(0, calculator.Add(5, 10));
    }

    [Fact]
    public void Matches_with_qualified_matchers()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        mock.Setup(b => b.Add(Arguments.Any<int>(), Arguments.Is(0)).Returns(7));

        Assert.Equal(7, calculator.Add(5, 0));
        Assert.Equal(0, calculator.Add(5, 1));
    }

    [Fact]
    public void Not_matches_other_values()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        mock.Setup(b => b.Add(Not(0), 1).Returns(9));

        Assert.Equal(9, calculator.Add(5, 1));
        Assert.Equal(0, calculator.Add(0, 1));
        Assert.Equal(0, calculator.Add(5, 2));
    }

    [Fact]
    public void Not_matches_null_when_its_value_is_not_null()
    {
        var mock = new Mock<IGreeter>();
        var greeter = mock.Instance;
        mock.Setup(b => b.Greet(Not("Bob")).Returns("Hello"));

        Assert.Equal("Hello", greeter.Greet("Ada"));
        Assert.Equal("Hello", greeter.Greet(null!));
        Assert.NotEqual("Hello", greeter.Greet("Bob"));
    }

    [Fact]
    public void Latest_setup_wins()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        mock.Setup(b => b.Add(Any<int>(), Any<int>()).Returns(1));
        mock.Setup(b => b.Add(1, 2).Returns(2));

        Assert.Equal(2, calculator.Add(1, 2));
        Assert.Equal(1, calculator.Add(3, 4));

        mock.Setup(b => b.Add(Any<int>(), Any<int>()).Returns(3));
        Assert.Equal(3, calculator.Add(1, 2));
    }

    [Fact]
    public void Returns_from_function_of_arguments()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        mock.Setup(b => b.Add(Any<int>(), Any<int>()).ReturnsUsing((int first, int second) => first + second));

        Assert.Equal(7, calculator.Add(3, 4));
    }

    [Fact]
    public void Returns_function_is_called_on_every_call()
    {
        var count = 0;
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        mock.Setup(b => b.Add(1, 2).ReturnsUsing((_, _) => ++count));

        calculator.Add(1, 2);
        Assert.Equal(2, calculator.Add(1, 2));
    }

    // The analyzer reports block lambdas at compile time; these tests cover the runtime checks behind it
#pragma warning disable DOPPEL001
    [Fact]
    public void A_setup_has_one_response()
    {
        var mock = new Mock<ICalculator>();

        Assert.Throws<MockException>(() => mock.Setup(b =>
        {
            var setup = b.Add(1, 2);
            setup.Returns(3);
            return setup.Returns(4);
        }));
    }

    [Fact]
    public void A_setup_lambda_makes_one_setup()
    {
        var mock = new Mock<ICalculator>();

        var exception = Assert.Throws<MockException>(() => mock.Setup(b =>
        {
            b.Clear();
            return b.Add(1, 2).Returns(3);
        }));
        Assert.Contains("must make one call on the mock", exception.Message, StringComparison.Ordinal);
    }
#pragma warning restore DOPPEL001

    [Fact]
    public void A_setup_lambda_returns_its_setup()
    {
        var mock = new Mock<ICalculator>();
        var other = new Mock<ICalculator>();
        ICompletedSetup? completed = null;
        other.Setup(b => completed = b.Clear());

        var exception = Assert.Throws<MockException>(() => mock.Setup(_ => completed!));
        Assert.Contains("must make one call on the mock", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Throws_exception()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        mock.Setup(b => b.Clear().Throws(new InvalidOperationException("nope")));

        var exception = Assert.Throws<InvalidOperationException>(calculator.Clear);
        Assert.Equal("nope", exception.Message);
    }

    [Fact]
    public void Callback_runs_with_arguments()
    {
        string? saved = null;
        var repositoryMock = new Mock<IRepository<string>>();
        var repository = repositoryMock.Instance;
        repositoryMock.Setup(b => b.Save(Any<string>()).Callback((string item) => saved = item));

        repository.Save("a");

        Assert.Equal("a", saved);
    }

    [Fact]
    public void Exceptions_from_delegates_reach_the_caller()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        mock.Setup(b => b.Clear().Callback(() => throw new InvalidOperationException()));

        Assert.Throws<InvalidOperationException>(calculator.Clear);
    }

    [Fact]
    public void Matchers_and_values_can_be_mixed()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        mock.Setup(b => b.Add(1, Any<int>()).Returns(5));
        mock.Setup(b => b.Add(Any<int>(), 1).Returns(6));

        Assert.Equal(5, calculator.Add(1, 9));
        Assert.Equal(6, calculator.Add(9, 1));
        Assert.Equal(0, calculator.Add(9, 9));
    }

    [Fact]
    public void A_default_value_next_to_a_matcher_of_its_type()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        mock.Setup(b => b.Add(0, Any<int>()).Returns(5));
        mock.Setup(b => b.Add(Any<int>(), 0).Returns(6));

        Assert.Equal(5, calculator.Add(0, 9));
        Assert.Equal(6, calculator.Add(9, 0));
        Assert.Equal(0, calculator.Add(1, 9));
    }

    [Fact]
    public void Out_arguments_get_a_plain_value()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        mock.Setup(b => b.TryParse("1", out Out(42)).Returns(true));

        Assert.True(calculator.TryParse("1", out var value));
        Assert.Equal(42, value);
        Assert.False(calculator.TryParse("2", out value));
        Assert.Equal(0, value);
    }

    [Fact]
    public void Out_arguments_match_anything()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        mock.Setup(b => b.TryParse(Any<string>(), out _).Returns(true));

        Assert.True(calculator.TryParse("1", out var value));
        Assert.Equal(0, value);
        mock.Verify(c => c.TryParse("1", out _), Times.Once);
    }

    [Fact]
    public void Ref_arguments_are_matched_by_their_value()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        mock.Setup(b => b.Accumulate(ref Ref(5), 1).Returns(true));

        var current = 5;
        Assert.True(calculator.Accumulate(ref current, 1));
        current = 6;
        Assert.False(calculator.Accumulate(ref current, 1));
        Assert.Equal(6, current);
    }

    [Fact]
    public void Out_arguments_can_be_computed_from_the_inputs()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        mock.Setup(b => b.TryParse(Any<string>(), out _).ReturnsUsing((string text, out int value) => int.TryParse(text, out value)));

        Assert.True(calculator.TryParse("12", out var value));
        Assert.Equal(12, value);
        Assert.False(calculator.TryParse("x", out _));
    }

    [Fact]
    public void Ref_arguments_can_be_assigned()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        mock.Setup(b => b.Accumulate(ref Ref(Any<int>()), Any<int>()).ReturnsUsing((ref int total, int value) =>
        {
            total += value;
            return true;
        }));

        var current = 5;
        Assert.True(calculator.Accumulate(ref current, 2));
        Assert.Equal(7, current);
    }

    [Fact]
    public void Out_arguments_take_no_predicates()
    {
        var mock = new Mock<ICalculator>();

#pragma warning disable DOPPEL002 // The misuse the analyzer reports is what the test checks at runtime
        Assert.Throws<MockException>(() => mock.Setup(b => b.TryParse("1", out Out(Any<int>(v => v > 1))).Returns(true)));
#pragma warning restore DOPPEL002
    }
}
