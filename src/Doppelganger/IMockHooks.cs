using System.Reflection;

namespace Doppelganger;

// Doppelganger.Isolation's part in every mock, set as MockCore.Hooks once one of its generated registrations runs
internal interface IMockHooks
{
    // Wraps the creation of the mocked instance, for a class mock that needs the profiler when it isn't working
    object Create(Type mocked, Func<object> create);

    // After the mocked instance is created, to intercept the extension methods the code under test calls on it
    void Created(MockCore core, object instance, Type mocked);

    // Added to a failing Verify's message: calls of the method that weren't counted, and why. Empty if there were none
    string DescribeUncounted(MockCore core, MethodInfo method);
}
