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
    public void Plain_default_value_before_a_matcher()
    {
        var formId = 0;
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        mock.Setup(b => b.Add(formId, It.IsAny<int>()).Returns(1));

        Assert.Equal(1, calculator.Add(0, 7));
        Assert.Equal(0, calculator.Add(7, 7));
        mock.Verify(c => c.Add(formId, It.IsAny<int>()), Times.Once);
        mock.Verify(c => c.Add(It.IsAny<int>(), 7), Times.Exactly(2));
    }

    [Fact]
    public void Plain_default_values_only()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        mock.Setup(b => b.Add(0, 0).Returns(1));

        Assert.Equal(1, calculator.Add(0, 0));
        Assert.Equal(0, calculator.Add(0, 1));
    }

    [Fact]
    public void Params_elements_mixed_with_default_values()
    {
        var mock = new Mock<IAccountService>();
        var service = mock.Instance;
        mock.Setup(b => b.DeleteByForm("form", 0, 0, It.Is<int>(i => i > 0)).Returns(1));

        Assert.Equal(1, service.DeleteByForm("form", 0, 0, 5));
        Assert.Equal(0, service.DeleteByForm("form", 0, 1, 5));
        Assert.Equal(0, service.DeleteByForm("form", 0, 0, 0));
    }

    [Fact]
    public void Out_and_ref_arguments_mixed_with_default_values()
    {
        var mock = new Mock<IRealWorld>();
        var world = mock.Instance;
        var calls = 0;
        mock.Setup(b => b.Update(ref It.Ref(0), It.IsAny<int>()).Callback((ref int counter, in int step) => calls++));
        mock.Setup(b => b.TryGet(It.IsAny<string>(), out It.Out<string?>(null)).Returns(true));

        var counter = 0;
        world.Update(ref counter, 3);
        counter = 1;
        world.Update(ref counter, 3);

        Assert.Equal(1, calls);
        Assert.True(world.TryGet("a", out _));
    }

    [Fact]
    public void Generic_method_with_a_matcher()
    {
        var mock = new Mock<IRealWorld>();
        var world = mock.Instance;
        mock.Setup(b => b.GetValue(It.IsAny<SettingDefinition<int>>()).Returns(3));

        Assert.Equal(3, world.GetValue(_validMinutes));
    }

    [Fact]
    public void Indexer_with_a_matcher()
    {
        var mock = new Mock<ICalculator>();
        var calculator = mock.Instance;
        mock.Setup(b => b.Indexer(It.Is<int>(i => i > 0)).Returns(1));

        Assert.Equal(1, calculator[1]);
        Assert.Equal(0, calculator[0]);
    }

    [Fact]
    public void Matcher_in_a_helper_is_reported()
    {
        var mock = new Mock<ICalculator>();

        var exception = Assert.Throws<MockException>(() => mock.Setup(b => b.Add(AnyNumber(), 1).Returns(1)));
        Assert.Contains("directly as the arguments", exception.Message, StringComparison.Ordinal);
    }

#pragma warning disable DOPPEL002 // The helper is what the test is about
    private static int AnyNumber() => It.IsAny<int>();
#pragma warning restore DOPPEL002
}
