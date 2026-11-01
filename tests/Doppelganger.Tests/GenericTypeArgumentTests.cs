using Doppelganger.Tests.Contracts;

namespace Doppelganger.Tests;

/// <summary>
/// A setup of a generic method matches calls whose reference type arguments derive from the setup's, as in Moq.
/// </summary>
public class GenericTypeArgumentTests
{
    [Fact]
    public void Void_method_called_with_a_derived_type_argument()
    {
        var mock = new Mock<IConsents>();
        var consents = mock.Instance;
        var saved = new List<string>();
        mock.Setup(b => b.Save(It.IsAny<ConsentTemplate>()).Callback(t => saved.Add(t.Name)));

        consents.Save(new CustomConsentTemplate("custom"));
        consents.Save(new ConsentTemplate("plain"));

        Assert.Equal(["custom", "plain"], saved);
    }

    [Fact]
    public void Matchers_typed_with_the_setup_type_argument_apply()
    {
        var mock = new Mock<IConsents>();
        var consents = mock.Instance;
        mock.Setup(b => b.Accepts(It.Is<ConsentTemplate>(t => t.Name == "a")).Returns(true));

        Assert.True(consents.Accepts(new CustomConsentTemplate("a")));
        Assert.False(consents.Accepts(new CustomConsentTemplate("b")));
    }

    [Fact]
    public void Latest_matching_setup_wins_between_exact_and_derived_type_arguments()
    {
        var mock = new Mock<IConsents>();
        var consents = mock.Instance;
        mock.Setup(b => b.Count<ConsentTemplate>().Returns(1));
        mock.Setup(b => b.Count<CustomConsentTemplate>().Returns(2));

        Assert.Equal(1, consents.Count<ConsentTemplate>());
        Assert.Equal(2, consents.Count<CustomConsentTemplate>());

        mock.Setup(b => b.Count<ConsentTemplate>().Returns(3));
        Assert.Equal(3, consents.Count<CustomConsentTemplate>());
    }

    [Fact]
    public void Value_type_arguments_match_exactly()
    {
        var mock = new Mock<IConsents>();
        var consents = mock.Instance;
        mock.Setup(b => b.Count<long>().Returns(1));
        mock.Setup(b => b.Count<object>().Returns(2));

        Assert.Equal(0, consents.Count<int>());
        Assert.Equal(1, consents.Count<long>());
        Assert.Equal(2, consents.Count<string>());
    }

    [Fact]
    public async Task Returned_value_must_fit_the_call_type_argument()
    {
        var mock = new Mock<IConsents>();
        var consents = mock.Instance;
        var plain = new ConsentTemplate("plain");
        mock.Setup(b => b.Get<ConsentTemplate>().Returns(plain));
        mock.Setup(b => b.LoadAsync<ConsentTemplate>().Returns(new CustomConsentTemplate("custom")));

        Assert.Same(plain, consents.Get<ConsentTemplate>());
        Assert.Null(consents.Get<CustomConsentTemplate>());
        Assert.Equal("custom", (await consents.LoadAsync<CustomConsentTemplate>())?.Name);

        mock.Setup(b => b.LoadAsync<ConsentTemplate>().Throws(new InvalidOperationException()));
        await Assert.ThrowsAsync<InvalidOperationException>(() => consents.LoadAsync<CustomConsentTemplate>());
    }

    [Fact]
    public void Function_returning_the_type_argument_applies_to_exact_calls_only()
    {
        var mock = new Mock<IConsents>();
        var consents = mock.Instance;
        mock.Setup(b => b.Get<ConsentTemplate>().ReturnsUsing(() => new CustomConsentTemplate("custom")));

        Assert.Equal("custom", consents.Get<ConsentTemplate>()?.Name);
        Assert.Null(consents.Get<CustomConsentTemplate>());
    }

    [Fact]
    public void Verify_counts_calls_with_derived_type_arguments()
    {
        var mock = new Mock<IConsents>();
        var consents = mock.Instance;

        consents.Save(new CustomConsentTemplate("a"));
        consents.Save(new ConsentTemplate("b"));

        mock.Verify(c => c.Save(It.IsAny<ConsentTemplate>()), Times.Exactly(2));
        mock.Verify(c => c.Save(It.IsAny<CustomConsentTemplate>()), Times.Once);
    }

    [Fact]
    public void Strict_mock_uses_derived_type_argument_matches()
    {
        var mock = new Mock<IConsents>(MockBehavior.Strict);
        var consents = mock.Instance;
        mock.Setup(b => b.Save(It.IsAny<ConsentTemplate>()));
        mock.Setup(b => b.Get<ConsentTemplate>().Returns(new ConsentTemplate("plain")));

        consents.Save(new CustomConsentTemplate("custom"));
        Assert.Throws<MockException>(() => consents.Get<CustomConsentTemplate>());
    }
}
