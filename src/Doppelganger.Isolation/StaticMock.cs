using System.ComponentModel;
using Doppelganger.Matching;
using Doppelganger.Setups;

namespace Doppelganger;

/// <summary>
/// Mocks the static members of <typeparamref name="T"/>, such as <c>DateTime.Now</c>, until disposed:
/// <c>using var clock = new StaticMock&lt;DateTime&gt;();</c>. Static classes can't be type arguments, so they get a
/// generated mock class instead, such as <c>FileStaticMock</c>.
/// </summary>
/// <remarks>
/// The mock answers every call the code under test (the test project's project references) makes to the type's
/// statics: with a setup, or else with the default (strict: an exception), and records it. Calls from other code, such
/// as the test itself, .NET or the test framework, run the real statics. The mock is active in the test (or async flow) that created it,
/// not in tests running in parallel; create it per test, as one in a fixture is shared by its tests. With several mocks
/// of one static, the latest with a matching setup answers. See docs/isolation.md.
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
            _engine.InterceptRegistered(typeof(T));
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
    public void Setup(Func<IMockedStatics<T>, ICompletedSetup> setup)
    {
        ArgumentNullException.ThrowIfNull(setup);
        var members = CreateMembers(nameof(Setup));
        _engine.Core.AddSetup(members.Single(StaticMockEngine.Run(setup, members, nameof(Setup)), nameof(Setup)).CreateSetup());
    }

    /// <summary>
    /// Verifies that a static was called the expected number of times in this mock's flow, such as
    /// <c>Verify(s =&gt; s.Now, Times.Once)</c>. Setters are verified with <c>s =&gt; s.Name.Set("a")</c>.
    /// </summary>
    public void Verify(Func<IMockedStatics<T>, ICall> call, Times times)
    {
        ArgumentNullException.ThrowIfNull(call);
        var members = CreateMembers(nameof(Verify));
        _engine.Core.Verify(members.Single(StaticMockEngine.Run(call, members, nameof(Verify)), nameof(Verify)).Matcher, times);
    }

    /// <summary>
    /// Sets up one static extension member declared for <typeparamref name="T"/>, such as
    /// <c>SetupExtension(e =&gt; e.Tomorrow.Returns(tomorrow))</c> for a C# 14 <c>extension(DateTime)</c> block's
    /// <c>static DateTime Tomorrow</c>. It behaves like the type's own statics. The lambda must return a complete setup, and the latest setup that matches a call wins.
    /// </summary>
    public void SetupExtension(Func<IMockedStaticExtensions<T>, ICompletedSetup> setup)
    {
        ArgumentNullException.ThrowIfNull(setup);
        var extensions = CreateExtensions(nameof(SetupExtension));
        _engine.Core.AddSetup(extensions.Single(StaticMockEngine.Run(setup, extensions, nameof(SetupExtension)), nameof(SetupExtension)).CreateSetup());
    }

    /// <summary>
    /// Verifies that a static extension member declared for <typeparamref name="T"/> was called the expected number of
    /// times in this mock's flow, such as <c>VerifyExtension(e =&gt; e.Tomorrow, Times.Once)</c>.
    /// </summary>
    public void VerifyExtension(Func<IMockedStaticExtensions<T>, ICall> call, Times times)
    {
        ArgumentNullException.ThrowIfNull(call);
        var extensions = CreateExtensions(nameof(VerifyExtension));
        _engine.Core.Verify(extensions.Single(StaticMockEngine.Run(call, extensions, nameof(VerifyExtension)), nameof(VerifyExtension)).Matcher, times);
    }

    /// <summary>
    /// Verifies that every call to a static, or static extension member, this mock's own lambdas named was matched by an
    /// earlier <c>Verify</c> or <c>VerifyExtension</c>. Calls to other statics are not counted.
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
        return new StaticMembers<T>(_engine, typeof(T));
    }

    private StaticExtensions<T> CreateExtensions(string method)
    {
        _engine.CheckActive(method);
        return new StaticExtensions<T>(_engine, typeof(T));
    }
}
