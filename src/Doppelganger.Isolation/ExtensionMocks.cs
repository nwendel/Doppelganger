using System.Collections.Immutable;
using System.Reflection;
using System.Runtime.CompilerServices;
using Doppelganger.Setups;
using Simulacra;
using Simulacra.Isolation;

namespace Doppelganger;

// Each extension method is intercepted once for the process, but only acts on calls the code under test makes (see
// Simulacra.Isolation's marked code) whose receiver is a mock instance that has it; everything else, the test itself
// included, runs the real code. The test's own calls on a mock instance are counted, for VerifyExtension's message. Like
// the mock's own members, such a call is answered by a setup, or with the default (strict: an exception), and recorded
// with the receiver as first argument, so VerifyExtension and VerifyNoOtherCalls see it.
internal static class ExtensionMocks
{
    private static readonly ExecuteNext _unhandled = static i => throw new InvalidOperationException($"{i.Method.Name} was not handled.");

    // Weak, so mocks aren't kept alive
    private static readonly ConditionalWeakTable<object, Receiver> _receivers = [];

    private static readonly Lock _lock = new();
    private static readonly Dictionary<MethodInfo, IDisposable> _intercepted = [];

    // By the receiver type they were generated for
    private static ImmutableList<(Type Receiver, MethodInfo Method)> _registered = [];

    [ThreadStatic]
    private static bool _handling;

    // Mocks created from now on answer the user's own calls of methods from creation. Called from module initializers,
    // before any test runs, so those calls are marked before their code first runs.
    public static void Register(Type receiver, IEnumerable<MethodInfo> methods)
    {
        var added = methods.ToArray();
        ImmutableInterlocked.Update(ref _registered, static (list, added) => list.AddRange(added.Where(a => !list.Contains(a))), added.Select(m => (receiver, m)).ToArray());
        IsolationHooks.Install();
        if (Interception.Failure is null)
        {
            foreach (var method in added)
            {
                Interception.MarkCalls(method);
            }
        }
    }

    public static void Intercept(MockCore core, object instance, IEnumerable<MethodInfo> methods)
    {
        if (Interception.Failure is { } failure)
        {
            throw new MockException($"Extension methods can't be mocked. {failure}");
        }

        var receiver = _receivers.GetValue(instance, _ => new Receiver(core));
        foreach (var method in methods)
        {
            receiver.Add(method);
            lock (_lock)
            {
                if (!_intercepted.ContainsKey(method))
                {
                    _intercepted.Add(method, Interception.InterceptFirstArgument(
                        method,
                        first => _receivers.TryGetValue(first, out var mock) && mock.Has(method),
                        (_, _, arguments, next) => Handle(method, arguments, next),
                        new InterceptionOptions { MarkedCallsOnly = true, ObservedCall = first => OnTestCall(method, first!) }));
                }
            }
        }
    }

    // A new mock, through IsolationHooks
    public static void OnCreated(MockCore core, object instance, Type mocked)
    {
        // Only those the user's own code calls; SetupExtension and VerifyExtension intercept the others they name. Extensions
        // on object only when named, or every mock would answer calls such as an assertion library's Should().
        var methods = _registered
            .Where(r => r.Receiver != typeof(object) && r.Receiver.IsAssignableFrom(mocked) && Interception.IsCalledFromMarkedCode(r.Method))
            .Select(static r => r.Method)
            .ToArray();
        if (methods.Length == 0)
        {
            return;
        }

        // Without the profiler the code under test's calls would run the real extensions on the mock, unnoticed: a
        // NullReferenceException deep in them, or a wrong result
        if (Interception.Failure is { } failure)
        {
            var names = methods.Select(static m => m.Name).Distinct().ToArray();
            var listed = string.Join(", ", names.Take(3)) + (names.Length > 3 ? $" and {names.Length - 3} more" : string.Empty);
            throw new MockException($"A mock of {Matching.Formatting.TypeName(mocked)} answers the extension methods the code under test calls on it ({listed}), but extension methods can't be mocked. {failure}");
        }

        Intercept(core, instance, methods);
    }

    // The generated code of a SetupExtension or VerifyExtension lambda records by reflection, which is marked as own code;
    // a call from the test project while one records is still answered like one
    private static bool OnTestCall(MethodInfo method, object instance)
    {
        if (MockCore.IsRecordingAny)
        {
            return true;
        }

        if (!_handling && _receivers.TryGetValue(instance, out var receiver))
        {
            IsolationHooks.AddTestCall(receiver.Core, method);
        }

        return false;
    }

    private static object? Handle(MethodInfo method, object?[] arguments, Func<object?[], object?> next)
    {
        // Calls from the mock's own work (e.g. a setup's callback) run as-is instead of re-entering
        if (_handling || arguments[0] is not { } instance || !_receivers.TryGetValue(instance, out var receiver))
        {
            return next(arguments);
        }

        var (result, passOn) = receiver.Decide(method, arguments, next);
        return passOn ? next(arguments) : result;
    }

    private sealed class Receiver(MockCore core)
    {
        private readonly ExtensionTarget _target = new(core);
        private ImmutableHashSet<MethodInfo> _methods = [];

        public MockCore Core => core;

        public bool Has(MethodInfo method) => _methods.Contains(method);

        public void Add(MethodInfo method) => ImmutableInterlocked.Update(ref _methods, static (set, m) => set.Add(m), method);

        public (object? Result, bool PassOn) Decide(MethodInfo method, object?[] arguments, Func<object?[], object?> next)
        {
            _handling = true;
            try
            {
                var invocation = StaticMockEngine.CreateInvocation(_target, method, arguments, next);
                if (core.IsRecording)
                {
                    return (core.Execute(invocation, _unhandled).ReturnValue, false);
                }

                // Another mock's lambda is recording
                if (MockCore.IsRecordingAny)
                {
                    return (null, true);
                }

                return (StaticMockEngine.Complete(invocation, core.Execute(invocation, _unhandled).ThrowIfException(), arguments), false);
            }
            finally
            {
                _handling = false;
            }
        }
    }
}
