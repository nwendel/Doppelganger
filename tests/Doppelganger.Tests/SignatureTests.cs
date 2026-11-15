using System.Diagnostics.CodeAnalysis;
using Doppelganger.Tests.Contracts;

namespace Doppelganger.Tests;

public class SignatureTests
{
    private static readonly string[] _names = ["a", "b"];

    [Fact]
    public void Params_member_can_be_set_up_with_any()
    {
        var mock = new Mock<IAccountService>();
        var service = mock.Instance;
        mock.Setup(b => b.Authenticate(Any<string[]>()).Returns(true));

        Assert.True(service.Authenticate("a", "b"));
        Assert.True(service.Authenticate());
    }

    [Fact]
    public void Params_member_matches_array_contents()
    {
        var mock = new Mock<IAccountService>();
        var service = mock.Instance;
        mock.Setup(b => b.Authenticate(_names).Returns(true));

        Assert.True(service.Authenticate("a", "b"));
        Assert.False(service.Authenticate("a"));
        mock.Verify(c => c.Authenticate(_names), Times.Once);
        mock.Verify(c => c.Authenticate(Any<string[]>(n => n.Length == 1)), Times.Once);
    }

    [Fact]
    public void Params_member_with_leading_parameters()
    {
        var mock = new Mock<IAccountService>();
        var service = mock.Instance;
        mock.Setup(b => b.Format("{0}", Any<object?[]>()).ReturnsUsing((string template, object?[] values) => string.Format(System.Globalization.CultureInfo.InvariantCulture, template, values)));

        Assert.Equal("1", service.Format("{0}", 1));
    }

    [Fact]
    public void Params_member_takes_separate_values_and_matchers()
    {
        var mock = new Mock<IAccountService>();
        var service = mock.Instance;
        mock.Setup(b => b.Authenticate("a", "b").Returns(true));
        mock.Setup(b => b.Authenticate(Any<string>(), "c").Returns(true));

        Assert.True(service.Authenticate("a", "b"));
        Assert.True(service.Authenticate("x", "c"));
        Assert.False(service.Authenticate("a"));
        Assert.False(service.Authenticate("a", "b", "c"));
        mock.Verify(c => c.Authenticate("a", "b"), Times.Once);
        mock.Verify(c => c.Authenticate(Any<string>(), Any<string>()), Times.Exactly(2));
        mock.Verify(c => c.Authenticate("a"), Times.Once);
        mock.Verify(c => c.Authenticate(Any<string>(), Any<string>(), Any<string>()), Times.Once);
    }

    [Fact]
    public void Params_member_with_no_arguments_matches_an_empty_call()
    {
        var mock = new Mock<IAccountService>();
        var service = mock.Instance;
        mock.Setup(b => b.Authenticate().Returns(true));

        Assert.True(service.Authenticate());
        Assert.False(service.Authenticate("a"));
        mock.Verify(c => c.Authenticate(), Times.Once);
    }

    [Fact]
    public void Params_member_with_null_matches_a_null_array()
    {
        var mock = new Mock<IAccountService>();
        var service = mock.Instance;
        mock.Setup(b => b.Authenticate(null!).Returns(true));

        Assert.True(service.Authenticate(null!));
        Assert.False(service.Authenticate());
    }

    [Fact]
    public void Params_member_after_optional_parameters()
    {
        var mock = new Mock<IAccountService>();
        var service = mock.Instance;
        mock.Setup(b => b.DeleteByForm("form", 1, 10, 11, Any<int>(i => i > 100)).Returns(3));
        mock.Setup(b => b.DeleteByForm("empty").Returns(-1));

        Assert.Equal(3, service.DeleteByForm("form", 1, 10, 11, 101));
        Assert.Equal(0, service.DeleteByForm("form", 1, 10, 11, 12));
        Assert.Equal(-1, service.DeleteByForm("empty"));
        mock.Verify(c => c.DeleteByForm("form", 1, 10, 11, Any<int>()), Times.Exactly(2));
    }

    [Fact]
    public void Params_collection_takes_separate_values()
    {
        var mock = new Mock<IAccountService>();
        var service = mock.Instance;
        mock.Setup(b => b.Count("a", "b").Returns(2));
        mock.Setup(b => b.Format("{0} {1}", Any<object?>(), 2).Returns("two"));

        Assert.Equal(2, service.Count("a", "b"));
        Assert.Equal(0, service.Count("a"));
        Assert.Equal("two", service.Format("{0} {1}", "x", 2));
        mock.Verify(c => c.Count(Any<IEnumerable<string>>()), Times.Exactly(2));
    }

    [Fact]
    [SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The test omits the optional cancellation token on purpose")]
    public async Task Optional_parameters_can_be_omitted_in_setups()
    {
        var mock = new Mock<IAccountService>();
        var service = mock.Instance;
        mock.Setup(b => b.FindAsync("a").Returns("found"));
        mock.Setup(b => b.Page("q").Returns(1));
        mock.Setup(b => b.Page("q", 20).Returns(2));

        Assert.Equal("found", await service.FindAsync("a"));
        Assert.Null(await service.FindAsync("a", new CancellationToken(canceled: true)));
        Assert.Equal(1, service.Page("q"));
        Assert.Equal(1, service.Page("q", 10, null));
        Assert.Equal(2, service.Page("q", 20));
        Assert.Equal(0, service.Page("q", 10, "name"));
        mock.Verify(c => c.Page("q"), Times.Exactly(2));
        mock.Verify(c => c.Page("q", sort: "name"), Times.Once);
    }

    [Fact]
    public async Task Nullable_parameters_and_results_take_null()
    {
        var mock = new Mock<IAccountService>();
        var service = mock.Instance;
        mock.Setup(b => b.FindAsync(null, Any<CancellationToken>()).ReturnsUsing((string? name, CancellationToken _) => name ?? "none"));

        Assert.Equal("none", await service.FindAsync(null, cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public void Members_of_generic_base_interfaces()
    {
        var mock = new Mock<IScheduledActionRepository>();
        var repository = mock.Instance;
        var action = new ScheduledAction(1);
        mock.Setup(b => b.Get(1).Returns(action));
        mock.Setup(b => b.Find(Any<Func<ScheduledAction, bool>>()).Returns([action]));
        mock.Setup(b => b.Count().Returns(1));

        repository.Add(action);

        Assert.Same(action, repository.Get(1));
        Assert.Single(repository.Find(static _ => true));
        Assert.Equal(1, repository.Count());
        mock.Verify(c => c.Add(action), Times.Once);
        mock.Verify(c => c.Get(Any<int>()), Times.Once);
    }

    [Fact]
    public void Members_of_several_constructions_of_a_generic_base_interface()
    {
        var mock = new Mock<IHandlers>();
        var handlers = mock.Instance;
        mock.Setup(b => b.Handle(1).Returns(true));
        mock.Setup(b => b.Handle("a").Returns(true));

        Assert.True(((IHandler<int>)handlers).Handle(1));
        Assert.True(((IHandler<string>)handlers).Handle("a"));
        Assert.False(((IHandler<int>)handlers).Handle(2));
        mock.Verify(c => c.Handle(1), Times.Once);
        mock.Verify(c => c.Handle(Any<string>()), Times.Once);
    }
}
