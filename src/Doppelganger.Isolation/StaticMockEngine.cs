using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Reflection;
using Doppelganger.Generated;
using Doppelganger.Matching;
using Doppelganger.Setups;
using Simulacra;
using Simulacra.Isolation;

namespace Doppelganger;

// Shared by StaticMock<T> and generated static class mocks. Active in the test that created it if the platform
// identifies tests, otherwise in its async flow.
internal sealed class StaticMockEngine : IDisposable
{
    private static readonly ExecuteNext _unhandled = static i => throw new InvalidOperationException($"{i.Method.Name} was not handled.");

    // Any flow
    private static readonly ConcurrentDictionary<MethodInfo, ImmutableList<StaticMockEngine>> _active = new();

    private static long _created;

    [ThreadStatic]
    private static bool _handling;

    // Set while a Setup or Verify lambda runs
    [ThreadStatic]
    private static int _lambdas;

    // The mock created last decides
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

        // Created in this synchronous constructor so it marks the caller's flow
        _scope = new InterceptionScope();
    }

    public MockCore Core { get; }

    public object Target => _target;

    // A generic method as its definition, of a type that isn't generic. With boxable arguments, by value or by reference.
    public static bool CanIntercept(MethodInfo? method)
        => method is { IsStatic: true, IsAbstract: false }
            && (!method.ContainsGenericParameters || (method.IsGenericMethodDefinition && method.DeclaringType is { ContainsGenericParameters: false }))
            && !method.ReturnType.IsByRef && !method.ReturnType.IsByRefLike && !method.ReturnType.IsPointer
            && method.GetParameters().All(static p => (p.ParameterType.IsByRef ? p.ParameterType.GetElementType()! : p.ParameterType) is { IsByRef: false, IsByRefLike: false, IsPointer: false, IsFunctionPointer: false });

    // The invocation keeps the values the call was made with: the hook assigns ref and out arguments from what is left
    // in arguments
    public static MethodInvocation CreateInvocation(ISimulacrum target, MethodInfo method, object?[] arguments, Func<object?[], object?> next)
        => new(target, method, HasOutputs(method) ? (object?[])arguments.Clone() : arguments, (_, original) => next(original));

    // The final values of a mocked call's ref and out arguments, for the hook to assign
    public static object? Complete(IMethodInvocation invocation, IMethodReturn result, object?[] arguments)
    {
        if (!ReferenceEquals(invocation.Arguments, arguments))
        {
            for (var i = 0; i < arguments.Length; i++)
            {
                arguments[i] = result.Arguments[i];
            }
        }

        return result.ReturnValue;
    }

    private static bool HasOutputs(MethodInfo method) => Array.Exists(method.GetParameters(), static p => p.ParameterType.IsByRef);

    // Internals included, for assemblies that grant the test [InternalsVisibleTo]
    public static IEnumerable<MethodInfo> FindMembers(Type type, string name)
    {
        const BindingFlags statics = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly;
        var property = type.GetProperty(name, statics);
        var methods = property is not null
            ? new[] { property.GetMethod, property.SetMethod }.OfType<MethodInfo>()
            : type.GetMethods(statics).Where(m => m.Name == name && !m.IsSpecialName);
        return methods.Where(CanIntercept);
    }

    public static TResult Run<TMembers, TResult>(Func<TMembers, TResult> lambda, TMembers members, string method)
    {
        MatcherCapture.Clear();
        _lambdas++;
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
            _lambdas--;
            MatcherCapture.Clear();
        }
    }

    public void CheckActive(string method)
    {
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
        }

        // Recording where the mock isn't active would run the real static
        if (!_scope.IsActive)
        {
            throw new MockException(_scope.TestName is { } test
                ? $"{_name}.{method} was called outside the test that created the mock ({test}), where the mock isn't active."
                : $"{_name}.{method} was called from another async flow than the one that created the mock, where the mock isn't active. Create the mock in the test method, or in code that runs in its flow.");
        }
    }

    // What the test project's lambdas name for the type, recorded from the mock's creation: its own statics by name,
    // and the implementations of its static extension members, which are on their declaring classes
    public void InterceptRegistered(Type type)
    {
        foreach (var name in StaticMockSupport.GetRegistered(type))
        {
            Intercept(FindMembers(type, name), named: false);
        }

        Intercept(StaticMockSupport.GetRegisteredExtensions(type).Where(CanIntercept), named: false);
    }

    // named: statics this mock's own lambdas name, which VerifyNoOtherCalls covers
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
                    _intercepted.Add(method, Interception.Intercept(method, _scope, (called, arguments, next) => Handle(method, called, arguments, next)));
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

        // A generic method is named by its definition
        Core.VerifyNoOtherCalls(method => Array.Exists(named, n => Accessors.IsSameMethod(n, method.IsGenericMethod ? method.GetGenericMethodDefinition() : method)));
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

    // While one of this mock's lambdas runs, the call is recorded. Otherwise the latest active mock decides for all:
    // each counts the call, the latest with a matching setup answers, else the latest with any setup returns the
    // default (or throws when strict). With no setups at all, the real code runs. method is what was intercepted, called
    // the method that was called: for a generic definition, the instantiation, which setups match by type argument.
    private object? Handle(MethodInfo method, MethodInfo called, object?[] arguments, Func<object?[], object?> next)
    {
        // Calls from the mock's own work (e.g. Environment inside a lock or a callback) run as-is
        if (_handling)
        {
            return next(arguments);
        }

        var (result, passOn) = Decide(method, called, arguments, next);
        return passOn ? next(arguments) : result;
    }

    private (object? Result, bool PassOn) Decide(MethodInfo method, MethodInfo called, object?[] arguments, Func<object?[], object?> next)
    {
        _handling = true;
        try
        {
            var invocation = CreateInvocation(_target, called, arguments, next);
            if (Core.IsRecording)
            {
                return (Core.Execute(invocation, _unhandled).ReturnValue, false);
            }

            // Another mock's lambda is recording
            if (MockCore.IsRecordingAny)
            {
                return (null, true);
            }

            StaticMockEngine[] mocks = _active.TryGetValue(method, out var registered) ? [.. registered.Where(static m => m._scope.IsActive).OrderByDescending(static m => m._id)] : [];
            if (mocks.Length == 0 || mocks[0] != this)
            {
                return (null, true);
            }

            var responder = Array.Find(mocks, m => m.Core.HasMatchingSetup(invocation)) ?? Array.Find(mocks, m => m.Core.HasSetupFor(called));

            // A lambda's own code that reads a static without a setup, such as Returns(DateTime.Now.AddHours(1)), isn't
            // a call of the code under test
            if (responder is null && _lambdas > 0)
            {
                return (null, true);
            }

            foreach (var mock in mocks)
            {
                if (mock != responder)
                {
                    mock.Core.AddCall(invocation, ranRealCode: responder is null);
                }
            }

            return responder is null
                ? (null, true)
                : (Complete(invocation, responder.Core.Execute(invocation, _unhandled).ThrowIfException(), arguments), false);
        }
        finally
        {
            _handling = false;
        }
    }

    // Invocations need a target
    private sealed class StaticTarget(MockCore core) : ISimulacrum
    {
        public IList<ISimulacrumBehavior> Behaviors { get; } = [core];
    }
}
