using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Reflection;
using Doppelganger.Matching;
using Doppelganger.Setups;
using Simulacra;
using Simulacra.Isolation;

namespace Doppelganger;

/// <summary>
/// What <see cref="StaticMock{T}"/> and the generated <see cref="StaticClassMock{TMembers}"/> classes share: a mock core, the scope the mock is active
/// in (the test that created it, when the test platform identifies it, or else its async flow), and the statics it
/// intercepts through the profiler.
/// </summary>
internal sealed class StaticMockEngine : IDisposable
{
    private static readonly ExecuteNext _unhandled = static i => throw new InvalidOperationException($"{i.Method.Name} was not handled.");

    // The mocks that intercept each static, in any flow
    private static readonly ConcurrentDictionary<MethodInfo, ImmutableList<StaticMockEngine>> _active = new();

    private static long _created;

    [ThreadStatic]
    private static bool _handling;

    // Orders the mocks of one static: the one created last decides
    private readonly long _id = Interlocked.Increment(ref _created);
    private readonly string _name;
    private readonly StaticTarget _target;
    private readonly InterceptionScope _scope;
    private readonly Lock _lock = new();
    private readonly Dictionary<MethodInfo, IDisposable> _intercepted = [];
    private readonly HashSet<MethodInfo> _named = [];
    private bool _disposed;

    public StaticMockEngine(MockBehavior behavior, string name)
    {
        _name = name;
        if (Interception.Failure is { } failure)
        {
            throw new MockException($"{name} can't intercept statics. {failure}");
        }

        Core = new MockCore(behavior);
        _target = new StaticTarget(Core);

        // Created in this synchronous constructor, so that the flow it marks is the caller's
        _scope = new InterceptionScope();
    }

    public MockCore Core { get; }

    /// <summary>
    /// Stands for the mock in its invocations and its lambdas' state.
    /// </summary>
    public object Target => _target;

    /// <summary>
    /// The statics a method with a body can have intercepted: not generic, and with arguments that can be boxed.
    /// </summary>
    public static bool CanIntercept(MethodInfo? method)
        => method is { IsStatic: true, IsAbstract: false, ContainsGenericParameters: false }
            && !method.ReturnType.IsByRef && !method.ReturnType.IsByRefLike && !method.ReturnType.IsPointer
            && method.GetParameters().All(static p => p.ParameterType is { IsByRef: false, IsByRefLike: false, IsPointer: false });

    /// <summary>
    /// The static methods of <paramref name="type"/> called <paramref name="name"/>, or the accessors of its static property
    /// of that name; internal ones included, for a type whose assembly grants the test [InternalsVisibleTo].
    /// </summary>
    public static IEnumerable<MethodInfo> FindMembers(Type type, string name)
    {
        const BindingFlags statics = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly;
        var property = type.GetProperty(name, statics);
        var methods = property is not null
            ? new[] { property.GetMethod, property.SetMethod }.OfType<MethodInfo>()
            : type.GetMethods(statics).Where(m => m.Name == name && !m.IsSpecialName);
        return methods.Where(CanIntercept);
    }

    /// <summary>
    /// Runs a <c>Setup</c> or <c>Verify</c> lambda. Every matcher it makes must be an argument of the call it makes.
    /// </summary>
    public static TResult Run<TMembers, TResult>(Func<TMembers, TResult> lambda, TMembers members, string method)
    {
        MatcherCapture.Clear();
        try
        {
            var result = lambda(members);
            if (MatcherCapture.Count > 0)
            {
                throw new MockException($"The lambda passed to {method} used Any, Not or Out outside the arguments of the call it makes, such as in Returns. Matchers only work as arguments of the static it calls.");
            }

            return result;
        }
        finally
        {
            MatcherCapture.Clear();
        }
    }

    /// <summary>
    /// Throws unless the mock can record calls here: it isn't disposed, and it's active in the calling test or flow.
    /// </summary>
    public void CheckActive(string method)
    {
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
        }

        // Recording a call where the mock isn't active would run the real static
        if (!_scope.IsActive)
        {
            throw new MockException(_scope.TestName is { } test
                ? $"{_name}.{method} was called outside the test that created the mock ({test}), where the mock isn't active."
                : $"{_name}.{method} was called from another async flow than the one that created the mock, where the mock isn't active. Create the mock in the test method, or in code that runs in its flow.");
        }
    }

    /// <summary>
    /// Intercepts <paramref name="methods"/>, unless they already are. <paramref name="named"/> is true for statics this
    /// mock's own lambdas name, which <see cref="VerifyNoOtherCalls"/> covers.
    /// </summary>
    public void Intercept(IEnumerable<MethodInfo> methods, bool named)
    {
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            foreach (var method in methods)
            {
                if (named)
                {
                    _named.Add(method);
                }

                if (_intercepted.ContainsKey(method))
                {
                    continue;
                }

                _active.AddOrUpdate(method, [this], (_, mocks) => mocks.Add(this));
                try
                {
                    _intercepted.Add(method, Interception.Intercept(method, _scope, (arguments, next) => Handle(method, arguments, next)));
                }
                catch
                {
                    Deactivate(method);
                    throw;
                }
            }
        }
    }

    public void VerifyNoOtherCalls()
    {
        CheckActive(nameof(VerifyNoOtherCalls));
        MethodInfo[] named;
        lock (_lock)
        {
            named = [.. _named];
        }

        Core.VerifyNoOtherCalls(method => Array.Exists(named, n => Accessors.IsSameMethod(n, method)));
    }

    public void Dispose()
    {
        KeyValuePair<MethodInfo, IDisposable>[] intercepted;
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            intercepted = [.. _intercepted];
            _intercepted.Clear();
        }

        foreach (var (method, handle) in intercepted)
        {
            handle.Dispose();
            Deactivate(method);
        }
    }

    private void Deactivate(MethodInfo method)
    {
        while (_active.TryGetValue(method, out var mocks) && mocks.Contains(this))
        {
            if (_active.TryUpdate(method, mocks.Remove(this), mocks))
            {
                return;
            }
        }
    }

    /// <summary>
    /// Handles a call to an intercepted static in this mock's scope. While a lambda of this mock runs, the call is recorded.
    /// Otherwise the latest mock of the static active here decides for all of them, and the others pass the call
    /// on: every one of them counts it, the latest with a matching setup answers it, or else the latest with any setup
    /// for the member gives its default value or, when strict, throws. A static none has a setup for runs its real code.
    /// </summary>
    private object? Handle(MethodInfo method, object?[] arguments, Func<object?[], object?> next)
    {
        // A static the mock's own work calls, such as a hooked Environment member inside a lock or a setup's callback,
        // runs as it is rather than re-entering the mock
        if (_handling)
        {
            return next(arguments);
        }

        var (result, passOn) = Decide(method, arguments, next);
        return passOn ? next(arguments) : result;
    }

    // What the mock answers, or whether it passes the call on, with re-entry blocked on this thread
    private (object? Result, bool PassOn) Decide(MethodInfo method, object?[] arguments, Func<object?[], object?> next)
    {
        _handling = true;
        try
        {
            var invocation = new MethodInvocation(_target, method, arguments, (_, original) => next(original));
            if (Core.IsRecording)
            {
                return (Core.Execute(invocation, _unhandled).ReturnValue, false);
            }

            // A lambda of another mock is recording its call
            if (MockCore.IsRecordingAny)
            {
                return (null, true);
            }

            StaticMockEngine[] mocks = _active.TryGetValue(method, out var registered) ? [.. registered.Where(static m => m._scope.IsActive).OrderByDescending(static m => m._id)] : [];
            if (mocks.Length == 0 || mocks[0] != this)
            {
                return (null, true);
            }

            var responder = Array.Find(mocks, m => m.Core.HasMatchingSetup(invocation)) ?? Array.Find(mocks, m => m.Core.HasSetupFor(method));
            foreach (var mock in mocks)
            {
                if (mock != responder)
                {
                    mock.Core.AddCall(invocation);
                }
            }

            return responder is null
                ? (null, true)
                : (responder.Core.Execute(invocation, _unhandled).ThrowIfException().ReturnValue, false);
        }
        finally
        {
            _handling = false;
        }
    }

    /// <summary>
    /// Stands for the static type in the mock's invocations, which need a target.
    /// </summary>
    private sealed class StaticTarget(MockCore core) : ISimulacrum
    {
        public IList<ISimulacrumBehavior> Behaviors { get; } = [core];
    }
}
