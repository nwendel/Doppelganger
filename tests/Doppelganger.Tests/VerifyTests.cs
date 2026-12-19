using Doppelganger.Tests.Contracts;

namespace Doppelganger.Tests;

public class VerifyTests
{
    [Fact]
    public void Verify_MatchingCalls_AreCounted()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;

        calculator.Add(1, 2);
        calculator.Add(1, 3);

        mock.Verify(c => c.Add(1, 2), t => t.Once);
        mock.Verify(c => c.Add(1, Any<int>()), t => t.Exactly(2));
        mock.Verify(c => c.Add(2, Any<int>()), t => t.Never);
        mock.Verify(c => c.Clear(), t => t.AtMost(1));
    }

    [Fact]
    public void Verify_Failure_ListsTheCalls()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;

        calculator.Add(1, 3);
        calculator.Name = "x";

        var exception = Assert.Throws<MockException>(() => mock.Verify(c => c.Add(1, Any<int>(b => b > 5)), t => t.AtLeast(1)));
        Assert.Equal(
            $"Expected ICalculator.Add(1, Any<int>(b => b > 5)) to be called at least once, but it was called 0 times.{Environment.NewLine}"
            + $"Calls made on the mock:{Environment.NewLine}    ICalculator.Add(1, 3){Environment.NewLine}    ICalculator.Name = \"x\"",
            exception.Message);
    }

    [Fact]
    public void Verify_Failure_DescribesNotAndAny()
    {
        var mock = new Mock<ICalculator>();

        var exception = Assert.Throws<MockException>(() => mock.Verify(c => c.Add(Not(0), Any<int>()), t => t.Once));
        Assert.StartsWith("Expected ICalculator.Add(Not(0), Any<int>()) to be called exactly once", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Verify_PropertyGetter_IsCounted()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;

        _ = calculator.Name;

        mock.Verify(c => c.Name, t => t.Once);
    }

    [Fact]
    public void Verify_AsyncMethod_IsCounted()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;

        _ = calculator.AddAsync(1, 2);

        mock.Verify(c => c.AddAsync(1, 2), t => t.Once);
    }

    [Fact]
    public void VerifyNoOtherCalls_EverythingVerified_Passes()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        calculator.Calculated += (_, _) => { };

        calculator.Add(1, 2);
        calculator.Clear();

        mock.Verify(c => c.Add(1, 2), t => t.Once);
        mock.Verify(c => c.Clear(), t => t.Once);
        mock.VerifyNoOtherCalls();
    }

    [Fact]
    public void VerifyNoOtherCalls_UnverifiedCalls_AreListed()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;

        calculator.Add(1, 2);
        calculator.Clear();
        mock.Verify(c => c.Add(1, 2), t => t.Once);

        var exception = Assert.Throws<MockException>(mock.VerifyNoOtherCalls);
        Assert.Contains("ICalculator.Clear()", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Add", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Verify_SetupAndVerifyLambdas_AreNotRecordedAsCalls()
    {
        var mock = new Mock<ICalculator>();
        mock.Setup(b => b.Add(1, 2).Returns(3));
        mock.Verify(c => c.Name.Set("a"), t => t.Never);

        mock.VerifyNoOtherCalls();
    }
}
