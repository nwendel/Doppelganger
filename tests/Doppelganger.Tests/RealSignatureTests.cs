using Doppelganger.Tests.Contracts;

namespace Doppelganger.Tests;

public class RealSignatureTests
{
    private static readonly SettingDefinition<int> _validMinutes = new("SmsCodeValidMinutes", 10);

    [Fact]
    public void Generic_method_infers_its_type_argument_from_a_plain_value()
    {
        var mock = new Mock<IRealWorld>();
        var world = mock.Instance;
        mock.Setup(b => b.GetValue(_validMinutes).Returns(5));

        Assert.Equal(5, world.GetValue(_validMinutes));
        mock.Verify(c => c.GetValue(_validMinutes), Times.Once);
    }

    [Fact]
    public void Plain_values_pick_the_overload_a_call_would()
    {
        var mock = new Mock<IRealWorld>();
        var world = mock.Instance;
        var staff = new StaffUser("staff");
        var user = new User("user");
        mock.Setup(b => b.Save(staff).Returns("staff"));
        mock.Setup(b => b.Save(user).Returns("user"));

        Assert.Equal("staff", world.Save(staff));
        Assert.Equal("user", world.Save(user));
        mock.Verify(c => c.Save(staff), Times.Once);
        mock.Verify(c => c.Save(user), Times.Once);
    }

    [Fact]
    public void Matchers_pick_the_overload_a_call_would()
    {
        var mock = new Mock<IRealWorld>();
        var world = mock.Instance;
        mock.Setup(b => b.Save(It.IsAny<StaffUser>()).Returns("staff"));
        mock.Setup(b => b.Save(It.IsAny<User>()).Returns("user"));

        Assert.Equal("staff", world.Save(new StaffUser("a")));
        Assert.Equal("user", world.Save(new User("b")));
        Assert.Equal("user", world.Save((User)new StaffUser("c")));
    }

    [Fact]
    public void Matcher_of_a_derived_type_mixes_with_a_plain_value()
    {
        var mock = new Mock<IRealWorld>();
        var world = mock.Instance;
        var staff = new StaffUser("staff");
        mock.Setup(b => b.Assign(It.Is<Journal>(j => j.Title == "daily"), staff).Returns(true));

        Assert.True(world.Assign(new Journal("daily"), staff));
        Assert.False(world.Assign(new Document("daily"), staff));
        Assert.False(world.Assign(new Journal("daily"), new StaffUser("other")));
        mock.Verify(c => c.Assign(It.IsAny<Journal>(), staff), Times.Once);
    }

    [Fact]
    public void User_defined_conversions_apply_to_plain_values()
    {
        var mock = new Mock<IRealWorld>();
        var world = mock.Instance;
        mock.Setup(b => b.Read("key").Returns("one"));
        mock.Setup(b => b.Read("key", It.Is<int>(v => v > 1)).Returns("many"));
        mock.Setup(b => b.Read(It.IsAny<CacheKey>(), 9).Returns("nine"));

        Assert.Equal("one", world.Read("key"));
        Assert.Equal("many", world.Read("key", 2));
        Assert.Equal("nine", world.Read("other", 9));
        Assert.Null(world.Read("other"));
    }

    [Fact]
    public void Interface_parameter_takes_a_plain_value()
    {
        var mock = new Mock<IRealWorld>();
        var world = mock.Instance;
        using var resource = new MemoryStream();
        mock.Setup(b => b.Accept(resource).Returns(true));

        Assert.True(world.Accept(resource));
        Assert.False(world.Accept(new MemoryStream()));
        mock.Verify(c => c.Accept(resource), Times.Once);
    }

    [Fact]
    public async Task Returns_takes_null()
    {
        var mock = new Mock<IRealWorld>();
        var world = mock.Instance;
        mock.Setup(b => b.FindName(1).Returns(null));
        mock.Setup(b => b.FindAge(1).Returns(null));
        mock.Setup(b => b.FindUser(1).Returns(null));
        mock.Setup(b => b.LookUpNameAsync(1).Returns(null));
        mock.Setup(b => b.FindName(2).ReturnsUsing(id => $"name {id}"));

        Assert.Null(world.FindName(1));
        Assert.Null(world.FindAge(1));
        Assert.Null(world.FindUser(1));
        Assert.Null(await world.LookUpNameAsync(1));
        Assert.Equal("name 2", world.FindName(2));
    }

    [Fact]
    public void Out_forms()
    {
        var mock = new Mock<IRealWorld>();
        var world = mock.Instance;
        mock.Setup(b => b.TryGet("fixed", out It.Out<string?>("value")).Returns(true));
        mock.Setup(b => b.TryGet("discard", out _).Returns(true));
        mock.Setup(b => b.TryGet("computed", out var unused).ReturnsUsing((string key, out string? value) =>
        {
            value = key.ToUpperInvariant();
            return true;
        }));

        Assert.True(world.TryGet("fixed", out var fixedValue));
        Assert.Equal("value", fixedValue);
        Assert.True(world.TryGet("discard", out var discarded));
        Assert.Null(discarded);
        Assert.True(world.TryGet("computed", out var computed));
        Assert.Equal("COMPUTED", computed);
        mock.Verify(c => c.TryGet(It.IsAny<string>(), out _), Times.Exactly(3));
    }

    [Fact]
    public void Ref_and_in_forms()
    {
        var mock = new Mock<IRealWorld>();
        var world = mock.Instance;
        var calls = new List<string>();
        var five = 5;
        mock.Setup(b => b.Update(ref five, 1).Callback((ref int counter, in int step) => calls.Add("local")));
        mock.Setup(b => b.Update(ref It.Ref(6), It.Is<int>(s => s > 1)).Callback((ref int counter, in int step) => calls.Add("helper")));
        mock.Setup(b => b.Update(ref It.Ref(It.IsAny<int>()), 9).Callback((ref int counter, in int step) => counter = -1));

        var counter = 5;
        world.Update(ref counter, 1);
        counter = 6;
        world.Update(ref counter, 2);
        counter = 7;
        world.Update(ref counter, 9);

        Assert.Equal(["local", "helper"], calls);
        Assert.Equal(-1, counter);
        mock.Verify(c => c.Update(ref It.Ref(It.IsAny<int>()), It.IsAny<int>()), Times.Exactly(3));
    }

    [Fact]
    public async Task Loose_mock_returns_empty_collections()
    {
        var world = new Mock<IRealWorld>().Instance;

        foreach (var user in world.Users())
        {
            Assert.Fail($"Unexpected user {user.Name}.");
        }

        Assert.Empty(await world.NamesAsync());
        Assert.Empty(await world.CountsAsync());
    }

    [Fact]
    public void Matcher_outside_the_call_is_reported()
    {
        var mock = new Mock<ICalculator>();

#pragma warning disable DOPPEL002 // The misuse the analyzer reports is what the test checks at runtime
        var exception = Assert.Throws<MockException>(() => mock.Setup(b => b.Add(1, 2).Returns(It.IsAny<int>())));
#pragma warning restore DOPPEL002
        Assert.Contains("outside the arguments", exception.Message, StringComparison.Ordinal);
    }
}
