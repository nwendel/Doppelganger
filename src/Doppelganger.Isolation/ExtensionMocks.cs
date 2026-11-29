using System.Collections.Immutable;
using System.Reflection;
using System.Runtime.CompilerServices;
using Doppelganger.Setups;
using Simulacra;
using Simulacra.Isolation;

namespace Doppelganger;

// Each extension method is intercepted once for the process, but only acts on calls whose receiver is a mock instance
// that has it; everything else runs the real code. Calls are recorded with the receiver as first argument, so
// VerifyExtension and VerifyNoOtherCalls see them. Like statics, real code runs until the mock has a setup.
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

    // Mocks created from now on record calls from creation, so VerifyExtension sees calls made before any setup
    public static void Register(Type receiver, IEnumerable<MethodInfo> methods)
    {
        ImmutableInterlocked.Update(ref _registered, static (list, added) => list.AddRange(added.Where(a => !list.Contains(a))), methods.Select(m => (receiver, m)).ToArray());
        MockCore.Created = OnCreated;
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
                        (arguments, next) => Handle(method, arguments, next)));
                }
            }
        }
    }

    private static void OnCreated(MockCore core, object instance, Type mocked)
    {
        // Without the profiler the mock is still created; setting up an extension reports why it can't be mocked
        var methods = _registered.Where(r => r.Receiver.IsAssignableFrom(mocked)).Select(static r => r.Method).ToArray();
        if (methods.Length > 0 && Interception.Failure is null)
        {
            Intercept(core, instance, methods);
        }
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

                // No setup yet: run the real code, but still count the call
                if (!core.HasSetupFor(method))
                {
                    core.AddCall(invocation, ranRealCode: true);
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
