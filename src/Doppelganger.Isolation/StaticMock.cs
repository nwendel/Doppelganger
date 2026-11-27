using System.ComponentModel;
using Doppelganger.Generated;
using Doppelganger.Matching;
using Doppelganger.Setups;

namespace Doppelganger;

/// <summary>
/// Mocks the static members of <typeparamref name="T"/>, such as <c>DateTime.Now</c>, for code running in the test, or
/// the async flow, that created it, until it is disposed: <c>using var clock = new StaticMock&lt;DateTime&gt;();</c>. The package's
/// profiler intercepts the statics. Static classes, which can't be type arguments, get a generated mock class instead, such
/// as <c>new FileStaticMock()</c> for <c>File</c>, in the class's namespace.
/// </summary>
/// <remarks>
/// <para>
/// <c>Setup</c> and <c>Verify</c> lambdas receive <typeparamref name="T"/>'s static methods and properties, generated with
/// their own signatures, as on <see cref="Mock{T}"/>. A static is taken over once it has a setup; every other static runs
/// its real code, but calls to the statics the test project's lambdas name are still recorded for <c>Verify</c>.
/// </para>
/// <para>
/// The mock is active in the flow that created it and in work started from it, such as awaits and <c>Task.Run</c>, but
/// not in other tests running in parallel. When Microsoft.Testing.Platform identifies the running test (MSTest with the
/// platform's diagnostics on), it is also active anywhere in the test that created it, such as in the test after an
/// <see langword="async"/> initialize method that created it. When several mocks of one static are active, the one
/// created last with a matching setup responds.
/// </para>
/// </remarks>
public sealed class StaticMock<T> : IDisposable
{
    private readonly StaticMockEngine _engine;

    /// <summary>
    /// Initializes a new instance of the <see cref="StaticMock{T}"/> class, active from now on in this test or async flow.
    /// Dispose it, usually with <c>using</c>, to give the statics back their real code.
    /// </summary>
    public StaticMock(MockBehavior behavior = MockBehavior.Loose)
    {
        if (typeof(T).IsGenericType)
        {
            throw new NotSupportedException($"The statics of the generic type {Formatting.TypeName(typeof(T))} can't be mocked yet.");
        }

        _engine = new StaticMockEngine(behavior, ToString());
        try
        {
            foreach (var name in StaticMockSupport.GetRegistered(typeof(T)))
            {
                _engine.Intercept(StaticMockEngine.FindMembers(typeof(T), name), named: false);
            }
        }
        catch
        {
            _engine.Dispose();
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
        _engine.Core.AddSetup(members.Single(StaticMockEngine.Run(setup, members, nameof(Setup)), nameof(Setup)).CreateSetup());
    }

    /// <summary>
    /// Verifies that a static was called the expected number of times in this mock's flow, such as
    /// <c>Verify(s =&gt; s.Now, Times.Once)</c>. Setters are verified with <c>s =&gt; s.Name.Set("a")</c>.
    /// </summary>
    public void Verify(Func<IStaticMembers<T>, ICall> call, Times times)
    {
        ArgumentNullException.ThrowIfNull(call);
        var members = CreateMembers(nameof(Verify));
        _engine.Core.Verify(members.Single(StaticMockEngine.Run(call, members, nameof(Verify)), nameof(Verify)).Matcher, times);
    }

    /// <summary>
    /// Verifies that every call to a static this mock's own <c>Setup</c> and <c>Verify</c> lambdas named was matched by
    /// an earlier <c>Verify</c>. Calls to other statics are not counted.
    /// </summary>
    public void VerifyNoOtherCalls() => _engine.VerifyNoOtherCalls();

    /// <summary>
    /// Ends the mock: from now on, its statics run their real code again, unless another mock is active.
    /// </summary>
    public void Dispose() => _engine.Dispose();

    /// <inheritdoc/>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public override bool Equals(object? obj) => base.Equals(obj);

    /// <inheritdoc/>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public override int GetHashCode() => base.GetHashCode();

    /// <inheritdoc/>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public override string ToString() => $"StaticMock<{typeof(T).Name}>";

    private StaticMembers<T> CreateMembers(string method)
    {
        _engine.CheckActive(method);
        return new StaticMembers<T>(_engine.Core, _engine.Target, name => _engine.Intercept(StaticMockEngine.FindMembers(typeof(T), name), named: true));
    }
}
