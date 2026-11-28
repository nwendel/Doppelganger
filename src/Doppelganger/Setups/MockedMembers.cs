using System.Diagnostics.CodeAnalysis;

namespace Doppelganger.Setups;

/// <summary>
/// What a <c>Setup</c> or <c>Verify</c> lambda receives. Generated members register the one call the lambda makes.
/// </summary>
internal abstract class MockedMembers(MockCore core, object instance)
{
    public MockCore Core { get; } = core;

    public object Instance { get; } = instance;

    public int Count { get; private set; }

    public object? Last { get; private set; }

    /// <summary>
    /// A lambda of the kind this state is passed to, for messages.
    /// </summary>
    public virtual string Example => "b => b.Add(1, 2).Returns(3)";

    public T Add<T>(T member)
        where T : class
    {
        Count++;
        Last = member;
        return member;
    }

    /// <summary>
    /// The call the lambda made and returned, checking that it made exactly one.
    /// </summary>
    public CallSetup Single(object? returned, string method)
    {
        if (Count != 1 || returned is not CallSetup call || !ReferenceEquals(call.Root, Last))
        {
            throw new MockException($"The lambda passed to {method} must make one call on the mock and return it, such as {Example}.");
        }

        return call;
    }
}

[SuppressMessage("StyleCop.CSharp.MaintainabilityRules", "SA1402:FileMayOnlyContainASingleType", Justification = "Generic and non-generic types with the same name share a file")]
internal sealed class MockedMembers<T>(MockCore core, T instance) : MockedMembers(core, instance), IMockedMembers<T>
    where T : class
{
}
