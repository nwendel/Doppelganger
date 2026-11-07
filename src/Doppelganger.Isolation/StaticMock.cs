using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.ComponentModel;
using System.Reflection;
using Doppelganger.Generated;
using Doppelganger.Matching;
using Doppelganger.Setups;
using Simulacra;
using Simulacra.Isolation;

namespace Doppelganger;

/// <summary>
/// Mocks the static members of <typeparamref name="T"/>, such as <c>DateTime.Now</c>, for code running in the async flow
/// that created it, until it is disposed: <c>using var clock = new StaticMock&lt;DateTime&gt;();</c>. The package's
/// profiler intercepts the statics.
/// </summary>
/// <remarks>
/// <para>
/// <c>Setup</c> and <c>Verify</c> lambdas receive <typeparamref name="T"/>'s static methods and properties, generated with
/// their own signatures, as on <see cref="Mock{T}"/>. A static is taken over once it has a setup; every other static runs
/// its real code, but calls to the statics the test project's lambdas name are still recorded for <c>Verify</c>.
/// </para>
/// <para>
/// The mock is active in the flow that created it and in work started from it, such as awaits and <c>Task.Run</c>, but
/// not in other tests running in parallel. When several mocks of one static are active, the one created last with a
/// setup for it responds.
/// </para>
/// </remarks>
public sealed class StaticMock<T> : IDisposable
{
    // Lookup of T's statics, internal ones included when T's assembly grants the test [InternalsVisibleTo]
    private const BindingFlags _statics = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly;

    private static readonly ExecuteNext _unhandled = static i => throw new InvalidOperationException($"{i.Method.Name} was not handled.");

    // The mocks that intercept each static, in any flow
    private static readonly ConcurrentDictionary<MethodInfo, ImmutableList<StaticMock<T>>> _active = new();

    private static long _created;

    // Orders the mocks of one static: the one created last decides
    private readonly long _id = Interlocked.Increment(ref _created);
    private readonly MockCore _core;
    private readonly StaticTarget _target;
    private readonly AsyncLocal<bool> _scope = new();
    private readonly Lock _lock = new();
    private readonly Dictionary<MethodInfo, IDisposable> _intercepted = [];
    private readonly HashSet<string> _named = new(StringComparer.Ordinal);
    private bool _disposed;

    /// <summary>
    /// Initializes a new instance of the <see cref="StaticMock{T}"/> class, active from now on in this async flow.
    /// Dispose it, usually with <c>using</c>, to give the statics back their real code.
    /// </summary>
    public StaticMock(MockBehavior behavior = MockBehavior.Loose)
    {
        if (typeof(T).IsGenericType)
        {
            throw new NotSupportedException($"The statics of the generic type {Formatting.TypeName(typeof(T))} can't be mocked yet.");
        }

        if (ProfilerBridge.Failure is { } failure)
        {
            throw new MockException($"StaticMock<{Formatting.TypeName(typeof(T))}> can't intercept statics. {failure}");
        }

        _core = new MockCore(behavior);
        _target = new StaticTarget(_core);

        // AsyncLocal changes made in a synchronous constructor stay visible to its caller, and flow into what it awaits
        _scope.Value = true;
        try
        {
            foreach (var name in StaticMockSupport.GetRegistered(typeof(T)))
            {
                InterceptMembers(name, named: false);
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    /// <summary>
    /// Sets up one static member, such as <c>Setup(s =&gt; s.Now.Returns(now))</c>. The lambda must return a complete
    /// setup: members that return a value need <c>Returns</c>, <c>ReturnsUsing</c> or <c>Throws</c>. The latest setup
    /// that matches a call wins.
    /// </summary>
    public void Setup(Func<IStaticMembers<T>, ICompletedSetup> setup)
    {
        ArgumentNullException.ThrowIfNull(setup);
        var members = CreateMembers(nameof(Setup));
        _core.AddSetup(members.Single(Run(setup, members, nameof(Setup)), nameof(Setup)).CreateSetup());
    }

    /// <summary>
    /// Verifies that a static was called the expected number of times in this mock's flow, such as
    /// <c>Verify(s =&gt; s.Now, Times.Once)</c>. Setters are verified with <c>s =&gt; s.Name.Set("a")</c>.
    /// </summary>
    public void Verify(Func<IStaticMembers<T>, ICall> call, Times times)
    {
        ArgumentNullException.ThrowIfNull(call);
        var members = CreateMembers(nameof(Verify));
        _core.Verify(members.Single(Run(call, members, nameof(Verify)), nameof(Verify)).Matcher, times);
    }

    /// <summary>
    /// Verifies that every call to a static this mock's own <c>Setup</c> and <c>Verify</c> lambdas named was matched by
    /// an earlier <c>Verify</c>. Calls to other statics are not counted.
    /// </summary>
    public void VerifyNoOtherCalls()
    {
        CheckActive(nameof(VerifyNoOtherCalls));
        string[] named;
        lock (_lock)
        {
            named = [.. _named];
        }

        _core.VerifyNoOtherCalls(method => named.Contains(Accessors.FindProperty(method)?.Name ?? method.Name, StringComparer.Ordinal));
    }

    /// <summary>
    /// Ends the mock: from now on, its statics run their real code again, unless another mock is active.
    /// </summary>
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

    /// <inheritdoc/>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public override bool Equals(object? obj) => base.Equals(obj);

    /// <inheritdoc/>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public override int GetHashCode() => base.GetHashCode();

    /// <inheritdoc/>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public override string ToString() => $"StaticMock<{typeof(T).Name}>";

    /// <summary>
    /// Runs a <c>Setup</c> or <c>Verify</c> lambda. Every matcher it makes must be an argument of the call it makes.
    /// </summary>
    private static TResult Run<TResult>(Func<IStaticMembers<T>, TResult> lambda, IStaticMembers<T> members, string method)
    {
        MatcherCapture.Clear();
        try
        {
            var result = lambda(members);
            if (MatcherCapture.Count > 0)
            {
                throw new MockException($"The lambda passed to {method} used Any, Not or Out outside the arguments of the call it makes, such as in Returns. Matchers only work as arguments of the mock's members.");
            }

            return result;
        }
        finally
        {
            MatcherCapture.Clear();
        }
    }

    // The statics a method with a body can have intercepted: not generic, and with arguments that can be boxed
    private static bool CanIntercept(MethodInfo? method)
        => method is { IsAbstract: false, ContainsGenericParameters: false }
            && !method.ReturnType.IsByRef && !method.ReturnType.IsByRefLike && !method.ReturnType.IsPointer
            && method.GetParameters().All(static p => p.ParameterType is { IsByRef: false, IsByRefLike: false, IsPointer: false });

    private StaticMembers<T> CreateMembers(string method)
    {
        ArgumentNullException.ThrowIfNull(method);
        CheckActive(method);
        return new StaticMembers<T>(_core, _target, name => InterceptMembers(name, named: true));
    }

    private void CheckActive(string method)
    {
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
        }

        // Recording a call in a flow where the mock isn't active would run the real static
        if (!_scope.Value)
        {
            throw new MockException($"{this}.{method} was called from another async flow than the one that created the mock, where the mock isn't active. Create the mock in the test method, or in code that runs in its flow.");
        }
    }

    /// <summary>
    /// Intercepts the static methods of <typeparamref name="T"/> called <paramref name="name"/>, or the accessors of its
    /// static property of that name, unless they already are. <paramref name="named"/> is true for a member this mock's
    /// own lambdas name.
    /// </summary>
    private void InterceptMembers(string name, bool named)
    {
        var property = typeof(T).GetProperty(name, _statics);
        MethodInfo?[] methods = property is not null
            ? [property.GetMethod, property.SetMethod]
            : [.. typeof(T).GetMethods(_statics).Where(m => m.Name == name && !m.IsSpecialName)];

        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (named)
            {
                _named.Add(name);
            }

            foreach (var method in methods)
            {
                if (CanIntercept(method) && !_intercepted.ContainsKey(method!))
                {
                    _active.AddOrUpdate(method!, [this], (_, mocks) => mocks.Add(this));
                    try
                    {
                        _intercepted.Add(method!, Interception.Intercept(method!, _scope, (arguments, next) => Handle(method!, arguments, next)));
                    }
                    catch
                    {
                        Deactivate(method!);
                        throw;
                    }
                }
            }
        }
    }

    /// <summary>
    /// Handles a call to an intercepted static in this mock's flow. While a lambda of this mock runs, the call is recorded.
    /// Otherwise the latest mock of the static active in the flow decides for all of them, and the others pass the call
    /// on: every one of them counts it, the latest with a matching setup answers it, or else the latest with any setup
    /// for the member gives its default value or, when strict, throws. A static none has a setup for runs its real code.
    /// </summary>
    private object? Handle(MethodInfo method, object?[] arguments, Func<object?[], object?> next)
    {
        var invocation = new MethodInvocation(_target, method, arguments, (_, original) => next(original));
        if (_core.IsRecording)
        {
            return _core.Execute(invocation, _unhandled).ReturnValue;
        }

        // A lambda of another mock is recording its call
        if (MockCore.IsRecordingAny)
        {
            return next(arguments);
        }

        StaticMock<T>[] mocks = _active.TryGetValue(method, out var registered) ? [.. registered.Where(static m => m._scope.Value).OrderByDescending(static m => m._id)] : [];
        if (mocks.Length == 0 || mocks[0] != this)
        {
            return next(arguments);
        }

        var responder = Array.Find(mocks, m => m._core.HasMatchingSetup(invocation)) ?? Array.Find(mocks, m => m._core.HasSetupFor(method));
        foreach (var mock in mocks)
        {
            if (mock != responder)
            {
                mock._core.AddCall(invocation);
            }
        }

        return responder is null
            ? next(arguments)
            : responder._core.Execute(invocation, _unhandled).ThrowIfException().ReturnValue;
    }

    /// <summary>
    /// Stands for the static type in the mock's invocations, which need a target.
    /// </summary>
    private sealed class StaticTarget(MockCore core) : ISimulacrum
    {
        public IList<ISimulacrumBehavior> Behaviors { get; } = [core];
    }
}
