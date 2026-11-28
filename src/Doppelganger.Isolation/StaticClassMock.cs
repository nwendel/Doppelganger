using System.ComponentModel;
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
    where TMembers : IMockedStaticClass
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
            _engine.InterceptRegistered(type);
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
    /// Sets up one static extension member declared for the mocked class, such as
    /// <c>SetupExtension(e =&gt; e.ReadAllJson(Any&lt;string&gt;()).Returns("{}"))</c> for a C# 14 <c>extension(File)</c>
    /// block's <c>static string ReadAllJson(string path)</c>. It behaves like the class's own statics: real code until
    /// its first setup, then taken over. The lambda must return a complete setup, and the latest setup that matches a
    /// call wins.
    /// </summary>
    /// <remarks>
    /// A static class can't be a type argument, so the lambda's members are typed by <typeparamref name="TMembers"/>,
    /// which stands for the mocked class.
    /// </remarks>
    public void SetupExtension(Func<IMockedStaticExtensions<TMembers>, ICompletedSetup> setup)
    {
        ArgumentNullException.ThrowIfNull(setup);
        var extensions = CreateExtensions(nameof(SetupExtension));
        _engine.Core.AddSetup(extensions.Single(StaticMockEngine.Run(setup, extensions, nameof(SetupExtension)), nameof(SetupExtension)).CreateSetup());
    }

    /// <summary>
    /// Verifies that a static extension member declared for the mocked class was called the expected number of times in
    /// this mock's flow, such as <c>VerifyExtension(e =&gt; e.ReadAllJson("a.json"), Times.Once)</c>.
    /// </summary>
    public void VerifyExtension(Func<IMockedStaticExtensions<TMembers>, ICall> call, Times times)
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
        var state = new StaticMembers(_engine, _type);
        return (state, _members(state));
    }

    private StaticExtensions<TMembers> CreateExtensions(string method)
    {
        _engine.CheckActive(method);
        return new StaticExtensions<TMembers>(_engine, _type);
    }
}
