using Doppelganger.Tests.Contracts;
using Simulacra;

namespace Doppelganger.Tests;

public class GenericHelperTests
{
    [Fact]
    public void New_MarkedGenericHelper_CreatesMocksThatCanBeSetUp()
    {
        var mock = MockOf<IGreeter>();
        mock.Setup(b => b.Greet(Any<string>()).ReturnsUsing(name => $"Hello {name}"));

        Assert.Equal("Hello Ada", mock.Instance.Greet("Ada"));
        mock.Verify(c => c.Greet("Ada"), t => t.Once);
    }

    [SimulacrumGenerator]
    private static Mock<T> MockOf<T>()
        where T : class
        => new Mock<T>(MockBehavior.Strict);
}
