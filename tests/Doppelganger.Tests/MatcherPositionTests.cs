using Doppelganger.Tests.Contracts;

namespace Doppelganger.Tests;

/// <summary>
/// The generated interceptors tell the runtime which arguments are written as matchers, so a plain argument equal to a
/// matcher's placeholder is still a plain argument.
/// </summary>
public class MatcherPositionTests
{
    private static readonly SettingDefinition<int> _validMinutes = new("SmsCodeValidMinutes", 10);

    [Fact]
    public void Setup_DefaultValueBeforeMatcher_MatchesExactly()
    {
        var formId = 0;
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        mock.Setup(b => b.Add(formId, Any<int>()).Returns(1));

        Assert.Equal(1, calculator.Add(0, 7));
        Assert.Equal(0, calculator.Add(7, 7));
        mock.Verify(c => c.Add(formId, Any<int>()), t => t.Once);
        mock.Verify(c => c.Add(Any<int>(), 7), t => t.Exactly(2));
    }

    [Fact]
    public void Setup_DefaultValuesOnly_MatchExactly()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        mock.Setup(b => b.Add(0, 0).Returns(1));

        Assert.Equal(1, calculator.Add(0, 0));
        Assert.Equal(0, calculator.Add(0, 1));
    }

    [Fact]
    public void Setup_ParamsElementsWithDefaultValues_MatchByPosition()
    {
        var mock = new Mock<IAccountService>();
        var service = mock.Instance;
        mock.Setup(b => b.DeleteByForm("form", 0, 0, Any<int>(i => i > 0)).Returns(1));

        Assert.Equal(1, service.DeleteByForm("form", 0, 0, 5));
        Assert.Equal(0, service.DeleteByForm("form", 0, 1, 5));
        Assert.Equal(0, service.DeleteByForm("form", 0, 0, 0));
    }

    [Fact]
    public void Setup_OutAndRefWithDefaultValues_MatchByPosition()
    {
        var mock = new Mock<IRealWorld>();
        var world = mock.Instance;
        var calls = 0;
        mock.Setup(b => b.Update(ref Ref(0), Any<int>()).Callback((ref int counter, in int step) => calls++));
        mock.Setup(b => b.TryGet(Any<string>(), out Out<string?>(null)).Returns(true));

        var counter = 0;
        world.Update(ref counter, 3);
        counter = 1;
        world.Update(ref counter, 3);

        Assert.Equal(1, calls);
        Assert.True(world.TryGet("a", out _));
    }

    [Fact]
    public void Setup_GenericMethodWithMatcher_Matches()
    {
        var mock = new Mock<IRealWorld>();
        var world = mock.Instance;
        mock.Setup(b => b.GetValue(Any<SettingDefinition<int>>()).Returns(3));

        Assert.Equal(3, world.GetValue(_validMinutes));
    }

    [Fact]
    public void Setup_IndexerWithMatcher_Matches()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        mock.Setup(b => b.Indexer(Any<int>(i => i > 0)).Returns(1));

        Assert.Equal(1, calculator[1]);
        Assert.Equal(0, calculator[0]);
    }

    [Fact]
    public void Setup_MatcherInAHelper_IsReported()
    {
        var mock = new Mock<ICalculator>();

        var exception = Assert.Throws<MockException>(() => mock.Setup(b => b.Add(AnyNumber(), 1).Returns(1)));
        Assert.Contains("directly as the arguments", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Setup_NamedArgumentBeforeMatcher_MatchesByPosition()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        mock.Setup(b => b.Add(a: 0, Any<int>()).Returns(1));

        Assert.Equal(1, calculator.Add(0, 7));
        Assert.Equal(0, calculator.Add(7, 7));
    }

    [Fact]
    public void Setup_GenericCodeWithDefaultValueBeforeMatcher_MatchesExactly()
    {
        var mock = new Mock<IKeyedCalculator<string>>();

        SetupInGenericCode(mock, "key");

        Assert.Equal(1, mock.Instance.Add("key", 0, 7));
        Assert.Equal(0, mock.Instance.Add("key", 7, 7));
        Assert.Equal(0, mock.Instance.Add("other", 0, 7));
        mock.Verify(c => c.Add("key", 0, Any<int>()), t => t.Once);
    }

    [Fact]
    public void Setup_GenericCodeWithGenericMethod_MatchesByPosition()
    {
        var mock = new Mock<IKeyedCalculator<int>>();

        SetupPickInGenericCode(mock, 0);

        Assert.Equal(2, mock.Instance.Pick(0, 0, 9));
        Assert.Equal(0, mock.Instance.Pick(0, 1, 9));
    }

    [Fact]
    public void Setup_MatchersWithoutInterceptedCall_Throws()
    {
        var mock = new Mock<ICalculator>();

#pragma warning disable DOPPEL001 // The method group is what the test is about
        var exception = Assert.Throws<MockException>(() => mock.Setup(SetupWithoutLambda));
#pragma warning restore DOPPEL001
        Assert.Contains("was not intercepted", exception.Message, StringComparison.Ordinal);
    }

    private static void SetupInGenericCode<TKey>(Mock<IKeyedCalculator<TKey>> mock, TKey key)
    {
        mock.Setup(b => b.Add(key, 0, Any<int>()).Returns(1));
        mock.Verify(c => c.Add(key, 0, Any<int>()), t => t.Never);
    }

    private static void SetupPickInGenericCode<TKey>(Mock<IKeyedCalculator<TKey>> mock, TKey key)
        => mock.Setup(b => b.Pick(key, 0, Any<int>()).Returns(2));

#pragma warning disable DOPPEL002 // The helpers are what the tests are about
    private static int AnyNumber() => Any<int>();

    private static ICompletedSetup SetupWithoutLambda(IMockedMembers<ICalculator> b) => b.Add(0, Any<int>()).Returns(1);
#pragma warning restore DOPPEL002
}
