using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using Doppelganger.Matching;
using Doppelganger.Setups;
using Simulacra;
using static Doppelganger.MockCore;

namespace Doppelganger;

/// <summary>
/// A mock of the interface, delegate type or class <typeparamref name="T"/>, created with <c>new Mock&lt;T&gt;()</c>, or
/// <c>new Mock&lt;T&gt;(x =&gt; x.New(...))</c> for a class, which names one of its constructors. With Doppelganger.Isolation, a
/// class is created with <c>new Mock&lt;T&gt;()</c> too, without running a constructor. It only has the members that
/// configure and check the mock; the mocked instance is <see cref="Instance"/>.
/// </summary>
/// <remarks>
/// <c>Setup</c> and <c>Verify</c> lambdas receive the mock's members, generated for every mocked type with the type's
/// own signatures; a class gets them for its public overridable members only. Arguments are plain values or matchers
/// from <see cref="Arguments"/>.
/// </remarks>
public sealed class Mock<T>
    where T : class
{
    private readonly MockCore _core;

    /// <summary>
    /// Initializes a new instance of the <see cref="Mock{T}"/> class: a mock of the interface or delegate type
    /// <typeparamref name="T"/>. A class is mocked with the constructor that chooses one of its constructors, or with
    /// Doppelganger.Isolation, with this one: no constructor of the class runs, as every member the test and the code
    /// under test can call goes to the mock. Configure and check it through this <see cref="Mock{T}"/>, and pass
    /// <see cref="Instance"/> to the code under test. The class behind it is generated at compile time for every type
    /// this constructor is called with.
    /// </summary>
    [SimulacrumGenerator]
    public Mock(MockBehavior behavior = MockBehavior.Loose)
    {
        _core = new MockCore(behavior);
        Instance = Create(() => Simulacrum.Create<T>([_core]));
        Created?.Invoke(_core, Instance, typeof(T));
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="Mock{T}"/> class: a mock of the class <typeparamref name="T"/>, created
    /// with the constructor and arguments the lambda names, such as <c>new Mock&lt;Repository&gt;(x =&gt; x.New("orders"))</c>,
    /// or <c>x =&gt; x.New()</c> for its parameterless constructor, so a class mock always reads as one. The lambda gets
    /// one <c>New</c> member per accessible constructor of the class, with the constructor's parameters; interfaces and
    /// delegates have none, and with Doppelganger.Isolation, neither do classes: use <c>new Mock&lt;T&gt;()</c>.
    /// Calls the constructor makes on the class's overridable members go through the mock, which has no setups yet.
    /// </summary>
    [SimulacrumGenerator(ConstructorArguments = true)]
    public Mock(Func<IMockConstructors<T>, IConstructorCall<T>> constructor, MockBehavior behavior = MockBehavior.Loose)
    {
        ArgumentNullException.ThrowIfNull(constructor);
        _core = new MockCore(behavior);
        if (Run(constructor, MockConstructors<T>.Instance, "the constructor") is not ConstructorCall<T> call)
        {
            throw new MockException("The lambda passed to the constructor must return one of the class's New members, such as x => x.New(\"orders\").");
        }

        Instance = Create(() => Simulacrum.Create<T>(call.Constructor, [_core]));
        Created?.Invoke(_core, Instance, typeof(T));
    }

    /// <summary>
    /// The mocked instance, to pass to the code under test.
    /// </summary>
    public T Instance { get; }

    internal MockCore Core => _core;

    /// <summary>
    /// Sets up one member of the mock, such as <c>Setup(b => b.Add(1, Any&lt;int&gt;()).Returns(3))</c>.
    /// The lambda must return a complete setup: members that return a value need <c>Returns</c>, <c>ReturnsUsing</c> or <c>Throws</c>.
    /// The latest setup that matches a call wins.
    /// </summary>
    public void Setup(Func<IMockedMembers<T>, ICompletedSetup> setup)
    {
        ArgumentNullException.ThrowIfNull(setup);
        var members = new MockedMembers<T>(_core, Instance);
        _core.AddSetup(members.Single(Run(setup, members, nameof(Setup)), nameof(Setup)).CreateSetup());
    }

    /// <summary>
    /// Verifies that a call was made the expected number of times, such as
    /// <c>Verify(c => c.Add(1, Any&lt;int&gt;()), Times.Once)</c>. Setters are verified with
    /// <c>c => c.Name.Set("a")</c>.
    /// </summary>
    public void Verify(Func<IMockedMembers<T>, ICall> call, Times times)
    {
        ArgumentNullException.ThrowIfNull(call);
        var members = new MockedMembers<T>(_core, Instance);
        _core.Verify(members.Single(Run(call, members, nameof(Verify)), nameof(Verify)).Matcher, times);
    }

    /// <summary>
    /// Verifies that every call on the mock was matched by an earlier <c>Verify</c>. Event subscriptions are not counted.
    /// </summary>
    public void VerifyNoOtherCalls() => _core.VerifyNoOtherCalls();

    /// <summary>
    /// Raises an event on the mock, such as <c>Raise(x => x.Changed += null, EventArgs.Empty)</c>.
    /// For <c>(object sender, ...)</c> events the sender is always <see cref="Instance"/>, so pass only the remaining arguments.
    /// </summary>
    [SuppressMessage("Design", "CA1030:Use events where appropriate", Justification = "Raises an event on the mocked instance; the mock itself does not expose an event")]
    public void Raise(Action<T> subscription, params object?[] arguments)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        ArgumentNullException.ThrowIfNull(arguments);
        _core.Raise(Instance, _core.Record(() => subscription(Instance), CallKind.Subscription, null), arguments);
    }

    // Every matcher the lambda makes must be an argument of its call
    internal static TResult Run<TMembers, TResult>(Func<TMembers, TResult> lambda, TMembers members, string method)
    {
        MatcherCapture.Clear();
        try
        {
            var result = lambda(members);
            if (MatcherCapture.Count > 0)
            {
                throw new MockException(members is IMockConstructors<T>
                    ? $"The lambda passed to {method} used Any, Not or Out. A constructor takes plain values."
                    : $"The lambda passed to {method} used Any, Not or Out outside the arguments of the call it makes, such as in Returns. Matchers only work as arguments of the mock's members.");
            }

            return result;
        }
        finally
        {
            MatcherCapture.Clear();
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
    public override string ToString() => $"Mock<{typeof(T).Name}>";

    // A class mock that needs Doppelganger.Isolation's profiler, when it isn't working
    private static T Create(Func<T> create)
    {
        try
        {
            return create();
        }
        catch (IsolationException ex)
        {
            throw new MockException($"Mock<{typeof(T).Name}> can't be created. {ex.Message}", ex);
        }
    }
}
