using Doppelganger.Generated;
using Doppelganger.Isolation.Target;
using Simulacra.Isolation;

namespace Doppelganger.Isolation.Tests;

public class ClassMockSupportTests
{
    [Fact]
    public void Create_IsolationFails_ThrowsMockException()
    {
        var failure = new IsolationException("The profiler didn't attach.");

        var ex = Assert.Throws<MockException>(() => ClassMockSupport.Create(typeof(Thermostat), () => throw failure));

        Assert.Equal("Mock<Thermostat> can't be created. The profiler didn't attach.", ex.Message);
        Assert.Same(failure, ex.InnerException);
    }

    [Fact]
    public void Create_Succeeds_ReturnsInstance()
    {
        var clock = new object();

        Assert.Same(clock, ClassMockSupport.Create(typeof(Thermostat), () => clock));
    }
}
