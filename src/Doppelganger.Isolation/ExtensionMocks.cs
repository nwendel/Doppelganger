using System.Collections.Immutable;
using System.Reflection;
using System.Runtime.CompilerServices;
using Doppelganger.Setups;
using Simulacra;
using Simulacra.Isolation;

namespace Doppelganger;

/// <summary>
/// The extension methods mocked on the instances of <see cref="Mock{T}"/>, through <c>SetupExtension</c> and
/// <c>VerifyExtension</c>. Each extension method is intercepted once, for the rest of the process, and only for its
/// calls whose first argument is a mock's instance that has it; every other call runs the real code. Such a call is
/// recorded in the mock's core, with the receiver as the first argument, so <c>VerifyExtension</c> and
/// <c>VerifyNoOtherCalls</c> cover it with the mocked type's own members. As for statics, an extension method is taken
/// over once the mock has a setup for it: before that it runs its real code, which calls the mocked type's members.
/// </summary>
internal static class ExtensionMocks
{
    private static readonly ExecuteNext _unhandled = static i => throw new InvalidOperationException($"{i.Method.Name} was not handled.");

    // The mocks that have extension methods, by instance, which they don't keep alive
    private static readonly ConditionalWeakTable<object, Receiver> _receivers = [];

    private static readonly Lock _lock = new();
    private static readonly Dictionary<MethodInfo, IDisposable> _intercepted = [];

    // The extension methods the test project's lambdas name, by the receiver type they were generated for
    private static ImmutableList<(Type Receiver, MethodInfo Method)> _registered = [];

    [ThreadStatic]
    private static bool _handling;

    /// <summary>
    /// Registers extension methods that SetupExtension and VerifyExtension lambdas name for mocks of
    /// <paramref name="receiver"/>, or a type that converts to it. Every such mock created from now on records their
    /// calls from its creation, so <c>VerifyExtension</c> sees calls made before any setup.
    /// </summary>
    public static void Register(Type receiver, IEnumerable<MethodInfo> methods)
    {
        ImmutableInterlocked.Update(ref _registered, static (list, added) => list.AddRange(added.Where(a => !list.Contains(a))), methods.Select(m => (receiver, m)).ToArray());
        MockCore.Created = OnCreated;
    }

    /// <summary>
    /// Intercepts <paramref name="methods"/>, extension methods whose receiver <paramref name="instance"/> converts to,
    /// for the mock with that instance and <paramref name="core"/>.
    /// </summary>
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
        // Without the profiler, the mock is still created; a setup of an extension method reports why it can't be mocked
        var methods = _registered.Where(r => r.Receiver.IsAssignableFrom(mocked)).Select(static r => r.Method).ToArray();
        if (methods.Length > 0 && Interception.Failure is null)
        {
            Intercept(core, instance, methods);
        }
    }

    private static object? Handle(MethodInfo method, object?[] arguments, Func<object?[], object?> next)
    {
        // A call the mock's own work makes, such as in a setup's callback, runs as it is rather than re-entering the mock
        if (_handling || arguments[0] is not { } instance || !_receivers.TryGetValue(instance, out var receiver))
        {
            return next(arguments);
        }

        var (result, passOn) = receiver.Decide(method, arguments, next);
        return passOn ? next(arguments) : result;
    }

    /// <summary>
    /// The extension methods intercepted for one mock's instance, and the mock's core that handles their calls.
    /// </summary>
    private sealed class Receiver(MockCore core)
    {
        private readonly ExtensionTarget _target = new(core);
        private ImmutableHashSet<MethodInfo> _methods = [];

        public bool Has(MethodInfo method) => _methods.Contains(method);

        public void Add(MethodInfo method) => ImmutableInterlocked.Update(ref _methods, static (set, m) => set.Add(m), method);

        // What the mock answers, or whether it passes the call on to the real code, with re-entry blocked on this thread
        public (object? Result, bool PassOn) Decide(MethodInfo method, object?[] arguments, Func<object?[], object?> next)
        {
            _handling = true;
            try
            {
                var invocation = new MethodInvocation(_target, method, arguments, (_, original) => next(original));
                if (core.IsRecording)
                {
                    return (core.Execute(invocation, _unhandled).ReturnValue, false);
                }

                // A lambda of another mock is recording its call
                if (MockCore.IsRecordingAny)
                {
                    return (null, true);
                }

                // Before its first setup, the extension runs its real code, and the call is still counted
                if (!core.HasSetupFor(method))
                {
                    core.AddCall(invocation);
                    return (null, true);
                }

                return (core.Execute(invocation, _unhandled).ThrowIfException().ReturnValue, false);
            }
            finally
            {
                _handling = false;
            }
        }
    }
}
