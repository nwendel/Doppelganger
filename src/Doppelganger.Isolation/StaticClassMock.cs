using System.ComponentModel;
using Doppelganger.Generated;
using Doppelganger.Setups;

namespace Doppelganger;

/// <summary>
/// The base of the mock classes generated for static classes, such as <c>FileStaticMock</c> for <c>File</c>, in the
/// class's namespace: mocks the statics of one static class for code running in the test, or the async flow, that
/// created it, until it is disposed. <typeparamref name="TMembers"/> is the class's statics with their own signatures,
/// as the <c>Setup</c> and <c>Verify</c> lambdas see them.
/// </summary>
/// <remarks>
/// Scope and rules are those of <see cref="StaticMock{T}"/>: a static is taken over once it has a setup, every other
/// static runs its real code, and calls to the statics the test project's lambdas name are recorded for
/// <c>Verify</c>.
/// </remarks>
public abstract class StaticClassMock<TMembers> : IDisposable
    where TMembers : IStaticClassMembers
{
    private readonly Type _type;
    private readonly Func<object, TMembers> _members;
    private readonly StaticMockEngine _engine;

    /// <summary>
    /// Initializes a new instance of the <see cref="StaticClassMock{TMembers}"/> class, active from now on in this
    /// test or async flow. Called by the generated constructor, with the mocked <paramref name="type"/> and a function that
    /// wraps a lambda's state in the generated members.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    protected StaticClassMock(Type type, MockBehavior behavior, Func<object, TMembers> members)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(members);
        _type = type;
        _members = members;
        _engine = new StaticMockEngine(behavior, GetType().Name);
        try
        {
            foreach (var name in StaticMockSupport.GetRegistered(type))
            {
                _engine.Intercept(StaticMockEngine.FindMembers(type, name), named: false);
            }
        }
        catch
        {
            _engine.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Sets up one static, such as <c>Setup(s =&gt; s.ReadAllText(Any&lt;string&gt;()).Returns("text"))</c>. The lambda
    /// must return a complete setup: statics that return a value need <c>Returns</c>, <c>ReturnsUsing</c> or
    /// <c>Throws</c>. The latest setup that matches a call wins.
    /// </summary>
    public void Setup(Func<TMembers, ICompletedSetup> setup)
    {
        ArgumentNullException.ThrowIfNull(setup);
        var (state, members) = CreateMembers(nameof(Setup));
        _engine.Core.AddSetup(state.Single(StaticMockEngine.Run(setup, members, nameof(Setup)), nameof(Setup)).CreateSetup());
    }

    /// <summary>
    /// Verifies that a static was called the expected number of times in this mock's flow, such as
    /// <c>Verify(s =&gt; s.Delete("a.txt"), Times.Once)</c>. Setters are verified with <c>s =&gt; s.Name.Set("a")</c>.
    /// </summary>
    public void Verify(Func<TMembers, ICall> call, Times times)
    {
        ArgumentNullException.ThrowIfNull(call);
        var (state, members) = CreateMembers(nameof(Verify));
        _engine.Core.Verify(state.Single(StaticMockEngine.Run(call, members, nameof(Verify)), nameof(Verify)).Matcher, times);
    }

    /// <summary>
    /// Verifies that every call to a static this mock's own <c>Setup</c> and <c>Verify</c> lambdas named was matched by
    /// an earlier <c>Verify</c>. Calls to other statics are not counted.
    /// </summary>
    public void VerifyNoOtherCalls() => _engine.VerifyNoOtherCalls();

    /// <summary>
    /// Ends the mock: from now on, its statics run their real code again, unless another mock is active.
    /// </summary>
    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    /// <inheritdoc/>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public override bool Equals(object? obj) => base.Equals(obj);

    /// <inheritdoc/>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public override int GetHashCode() => base.GetHashCode();

    /// <inheritdoc/>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public override string ToString() => GetType().Name;

    /// <summary>
    /// Ends the mock when <paramref name="disposing"/> is true.
    /// </summary>
    protected virtual void Dispose(bool disposing)
    {
        if (disposing)
        {
            _engine.Dispose();
        }
    }

    private (StaticMembers State, TMembers Members) CreateMembers(string method)
    {
        _engine.CheckActive(method);
        var state = new StaticMembers(_engine.Core, _engine.Target, name => _engine.Intercept(StaticMockEngine.FindMembers(_type, name), named: true));
        return (state, _members(state));
    }
}
