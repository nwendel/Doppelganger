using System.Reflection;
using System.Runtime.CompilerServices;
using Doppelganger.Matching;
using Simulacra.Isolation;

namespace Doppelganger;

// Doppelganger.Isolation's part in every mock: turns the profiler's failures into a MockException, intercepts the
// extension methods the code under test calls on a new mock, and counts the calls the test project makes itself, which
// run the real code, so a failing Verify can tell why they weren't counted
internal sealed class IsolationHooks : IMockHooks
{
    private static readonly IsolationHooks _instance = new();

    // By mock, weak so mocks aren't kept alive; by the method intercepted, a generic one as its definition
    private readonly ConditionalWeakTable<MockCore, Dictionary<MethodInfo, int>> _testCalls = [];

    // Called before a mock needs them: by the generated registrations, and by static mocks
    public static void Install() => MockCore.Hooks = _instance;

    // For a call the test project made itself
    public static void AddTestCall(MockCore core, MethodInfo method)
    {
        var calls = _instance._testCalls.GetValue(core, static _ => []);
        lock (calls)
        {
            calls[method] = calls.GetValueOrDefault(method) + 1;
        }
    }

    public object Create(Type mocked, Func<object> create)
    {
        try
        {
            return create();
        }
        catch (IsolationException ex)
        {
            throw new MockException($"Mock<{mocked.Name}> can't be created. {ex.Message}", ex);
        }
    }

    public void Created(MockCore core, object instance, Type mocked) => ExtensionMocks.OnCreated(core, instance, mocked);

    public string DescribeUncounted(MockCore core, MethodInfo method)
    {
        if (!_testCalls.TryGetValue(core, out var calls))
        {
            return string.Empty;
        }

        int count;
        lock (calls)
        {
            count = calls.Where(c => c.Key.MetadataToken == method.MetadataToken && c.Key.Module == method.Module).Sum(static c => c.Value);
        }

        return count == 0
            ? string.Empty
            : $" {Formatting.Member(method)} was called {Times.Format(count)} from the test itself, which isn't intercepted: only calls from the code under test, in the projects the test project references, are.";
    }
}
