using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Reflection;
using System.Runtime.CompilerServices;
using Doppelganger.Generated;
using Doppelganger.Matching;
using Doppelganger.Setups;
using Simulacra;
using Simulacra.Isolation;

namespace Doppelganger;

// Shared by StaticMock<T> and generated static class mocks. Active in the test that created it if the platform
// identifies tests, otherwise in its async flow. It answers the calls the code under test makes (the test project's
// project references, Simulacra.Isolation's marked code) to the type's statics and static extension members: with a
// setup, or the default (strict: an exception), and records each. Calls from anything else, such as the test itself, the
// test framework or .NET, run the real code; the test's own are counted, for Verify's message.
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
    private readonly TestScope _scope;
    private readonly Lock _lock = new();
    private readonly Dictionary<MethodInfo, IDisposable> _intercepted = [];
    private bool _disposed;

    public StaticMockEngine(MockBehavior behavior, string name)
    {
        _name = name;
        if (Interception.Failure is { } failure)
        {
            throw new MockException($"{name} can't intercept statics. {failure}");
        }

        IsolationHooks.Install();
        Core = new MockCore(behavior);
        _target = new StaticTarget(Core);

        // Created in this synchronous constructor so it marks the caller's flow
        _scope = new TestScope();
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

    // The members of type's extension blocks, by name and implementation parameters. The compiler's skeleton of each is a
    // nested [Extension] type with a stub per member, marked with its marker type, whose <Extension>$ method takes the
    // receiver. An instance member's implementation takes the receiver first.
    private static List<(string Name, Type[] Parameters)> GetBlockMembers(Type type)
    {
        const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        var members = new List<(string Name, Type[] Parameters)>();
        foreach (var block in type.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic).Where(static t => t.IsSpecialName && t.IsDefined(typeof(ExtensionAttribute), inherit: false)))
        {
            foreach (var stub in block.GetMethods(all))
            {
                if (stub.CustomAttributes.FirstOrDefault(static a => a.AttributeType.FullName == "System.Runtime.CompilerServices.ExtensionMarkerAttribute")?.ConstructorArguments[0].Value is not string marker)
                {
                    continue;
                }

                var parameters = stub.GetParameters().Select(static p => p.ParameterType);
                if (!stub.IsStatic && block.GetNestedType(marker, BindingFlags.Public | BindingFlags.NonPublic)?.GetMethod("<Extension>$", all)?.GetParameters() is [var receiver])
                {
                    parameters = parameters.Prepend(receiver.ParameterType);
                }

                members.Add((stub.Name, [.. parameters]));
            }
        }

        return members;
    }

    private static bool IsImplementation(MethodInfo method, (string Name, Type[] Parameters) member)
        => method.Name == member.Name && method.GetParameters() is var parameters && parameters.Length == member.Parameters.Length
            && parameters.Zip(member.Parameters).All(static p => IsSame(p.First.ParameterType, p.Second));

    // A generic block's type parameters are the stub's type's and the implementation's own, so any two match
    private static bool IsSame(Type implementation, Type stub)
    {
        if (implementation.IsGenericParameter || stub.IsGenericParameter)
        {
            return implementation.IsGenericParameter && stub.IsGenericParameter;
        }

        if (implementation.HasElementType)
        {
            return stub.HasElementType && implementation.IsByRef == stub.IsByRef && implementation.IsArray == stub.IsArray && IsSame(implementation.GetElementType()!, stub.GetElementType()!);
        }

        if (implementation.IsGenericType)
        {
            return stub.IsGenericType && implementation.GetGenericTypeDefinition() == stub.GetGenericTypeDefinition()
                && implementation.GetGenericArguments().Zip(stub.GetGenericArguments()).All(static p => IsSame(p.First, p.Second));
        }

        return implementation == stub;
    }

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

    // Hooks the methods and marks their calls in the user's own code, ahead of any mock: called from the generated module
    // initializers, as code that is already running can't be marked
    public static void PrepareOwnCalls(IEnumerable<MethodInfo> methods)
    {
        if (Interception.Failure is not null)
        {
            return;
        }

        foreach (var method in methods.Where(CanIntercept))
        {
            Interception.MarkCalls(method);
        }
    }

    public void CheckActive(string method)
    {
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
        }

        // The runtime may refuse a rewrite after the mock was created; its calls then never reach the mock
        if (Interception.Failure is { } failure)
        {
            throw new MockException($"{_name} can't intercept statics. {failure}");
        }

        // Recording where the mock isn't active would run the real static
        if (!_scope.IsActive)
        {
            throw new MockException(_scope.TestName is { } test
                ? $"{_name}.{method} was called outside the test that created the mock ({test}), where the mock isn't active."
                : $"{_name}.{method} was called from another async flow than the one that created the mock, where the mock isn't active. Create the mock in the test method, or in code that runs in its flow.");
        }
    }

    // Everything of the type the user's own code calls, from the mock's creation: its statics, and the implementations of
    // the static extension members declared for it, which are on their declaring classes. Its own extensions, classic and
    // block members, run the real code: they're set up with SetupExtension on a mock of what they extend.
    public void InterceptRegistered(Type type)
    {
        var blocks = GetBlockMembers(type);
        Intercept(Interception.CalledStaticsOf(type).Where(m => CanIntercept(m) && !m.IsDefined(typeof(ExtensionAttribute), inherit: false) && !blocks.Any(b => IsImplementation(m, b))));
        Intercept(StaticMockSupport.GetRegisteredExtensions(type).Where(static m => CanIntercept(m) && Interception.IsCalledFromMarkedCode(m)));
    }

    public void Intercept(IEnumerable<MethodInfo> methods)
    {
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            foreach (var method in methods)
            {
                if (_intercepted.ContainsKey(method))
                {
                    continue;
                }

                _active.AddOrUpdate(method, [this], (_, mocks) => mocks.Add(this));
                try
                {
                    _intercepted.Add(method, Interception.Intercept(
                        method,
                        (called, _, arguments, next) => Handle(method, called, arguments, next),
                        new InterceptionOptions { IsActive = () => _scope.IsActive, MarkedCallsOnly = true, ObservedCall = _ => OnTestCall(method) }));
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
        Core.VerifyNoOtherCalls();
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

    // A call the test project makes itself. The generated code of a Setup or Verify lambda calls the static to record
    // it, which is answered as own code; one the lambda's own code makes, such as Returns(DateTime.Now.AddHours(1)),
    // isn't counted.
    private bool OnTestCall(MethodInfo method)
    {
        if (MockCore.IsRecordingAny)
        {
            return true;
        }

        if (_lambdas == 0 && !_handling)
        {
            IsolationHooks.AddTestCall(Core, method);
        }

        return false;
    }

    // While one of this mock's lambdas runs, the call is recorded. Otherwise the latest active mock decides for all: each
    // counts the call, and the latest with a matching setup answers, else the latest mock returns the default (or throws
    // when strict). Only calls from the user's own code get here. method is what was intercepted, called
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

            var responder = Array.Find(mocks, m => m.Core.HasMatchingSetup(invocation));

            // A lambda's own code that reads a static without a setup, such as Returns(DateTime.Now.AddHours(1)), isn't
            // a call of the code under test
            if (responder is null && _lambdas > 0)
            {
                return (null, true);
            }

            responder ??= mocks[0];
            foreach (var mock in mocks)
            {
                if (mock != responder)
                {
                    mock.Core.AddCall(invocation);
                }
            }

            return (Complete(invocation, responder.Core.Execute(invocation, _unhandled).ThrowIfException(), arguments), false);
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
