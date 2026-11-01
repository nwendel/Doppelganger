using Doppelganger.Tests.Contracts;
using Simulacra;

namespace Doppelganger.Tests;

public class GenericHelperTests
{
    [Fact]
    public void Marked_generic_helper_creates_mocks_that_can_be_set_up()
    {
        var mock = MockOf<IGreeter>();
        mock.Setup(b => b.Greet(It.IsAny<string>()).ReturnsUsing(name => $"Hello {name}"));

        Assert.Equal("Hello Ada", mock.Instance.Greet("Ada"));
        mock.Verify(c => c.Greet("Ada"), Times.Once);
    }

    [SimulacrumGenerator]
    private static Mock<T> MockOf<T>()
        where T : class
        => new Mock<T>(MockBehavior.Strict);
}
