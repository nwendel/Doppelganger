using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using Doppelganger.Setups;
using Simulacra;
using static Doppelganger.MockCore;

namespace Doppelganger;

/// <summary>
/// Creates mocks.
/// </summary>
public static class Mock
{
    /// <summary>
    /// Creates a mock of the interface <typeparamref name="T"/>. Configure and check it through the returned
    /// <see cref="Mock{T}"/>, and pass <see cref="Mock{T}.Instance"/> to the code under test.
    /// The class behind it is generated at compile time for every interface this method is called with.
    /// </summary>
    [SimulacrumGenerator]
    public static Mock<T> Of<T>(MockBehavior behavior = MockBehavior.Loose)
        where T : class
        => new(behavior);
}

/// <summary>
/// A mock of the interface <typeparamref name="T"/>, created by <see cref="Mock.Of{T}(MockBehavior)"/>.
/// It only has the members that configure and check the mock; the mocked instance is <see cref="Instance"/>.
/// </summary>
/// <remarks>
/// <c>Setup</c> and <c>Verify</c> lambdas receive the mock's members, generated for every mocked interface with an
/// <see cref="Arg{T}"/> for every parameter.
/// </remarks>
[SuppressMessage("StyleCop.CSharp.MaintainabilityRules", "SA1402:FileMayOnlyContainASingleType", Justification = "Generic and non-generic types with the same name share a file")]
public sealed class Mock<T>
    where T : class
{
    private readonly MockCore _core;

    internal Mock(MockBehavior behavior)
    {
        _core = new MockCore(behavior);
        Instance = (T)Simulacrum.Create([typeof(T)], [_core]);
    }

    /// <summary>
    /// The mocked instance, to pass to the code under test.
    /// </summary>
    public T Instance { get; }

    /// <summary>
    /// Sets up one member of the mock, such as <c>Setup(b => b.Add(1, It.IsAny&lt;int&gt;()).Returns(3))</c>.
    /// The lambda must return a complete setup: members that return a value need <c>Returns</c> or <c>Throws</c>.
    /// The latest setup that matches a call wins.
    /// </summary>
    public void Setup(Func<IMockedMembers<T>, ICompletedSetup> setup)
    {
        ArgumentNullException.ThrowIfNull(setup);
        var members = new MockedMembers<T>(_core, Instance);
        _core.AddSetup(members.Single(setup(members), nameof(Setup)).CreateSetup());
    }

    /// <summary>
    /// Verifies that a call was made the expected number of times, such as
    /// <c>Verify(c => c.Add(1, It.IsAny&lt;int&gt;()), Times.Once)</c>. Setters are verified with
    /// <c>c => c.Name.Set("a")</c>.
    /// </summary>
    public void Verify(Func<IMockedMembers<T>, ICall> call, Times times)
    {
        ArgumentNullException.ThrowIfNull(call);
        var members = new MockedMembers<T>(_core, Instance);
        _core.Verify(members.Single(call(members), nameof(Verify)).Matcher, times);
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

    /// <inheritdoc/>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public override bool Equals(object? obj) => base.Equals(obj);

    /// <inheritdoc/>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public override int GetHashCode() => base.GetHashCode();

    /// <inheritdoc/>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public override string ToString() => $"Mock<{typeof(T).Name}>";
}
