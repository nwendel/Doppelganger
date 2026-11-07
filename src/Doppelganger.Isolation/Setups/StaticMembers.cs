using System.Diagnostics.CodeAnalysis;

namespace Doppelganger.Setups;

/// <summary>
/// What a <see cref="StaticMock{T}"/> <c>Setup</c> or <c>Verify</c> lambda receives. Generated members make sure the
/// static they name is intercepted, then register the one call the lambda makes.
/// </summary>
internal abstract class StaticMembers(MockCore core, object owner, Action<string> intercept) : MockedMembers(core, owner)
{
    /// <summary>
    /// Makes the mock intercept the members of its type with this name, before a call to one is recorded, so that
    /// recording never runs the real member.
    /// </summary>
    public void Intercept(string name) => intercept(name);
}

[SuppressMessage("StyleCop.CSharp.MaintainabilityRules", "SA1402:FileMayOnlyContainASingleType", Justification = "Generic and non-generic types with the same name share a file")]
internal sealed class StaticMembers<T>(MockCore core, object owner, Action<string> intercept) : StaticMembers(core, owner, intercept), IStaticMembers<T>
{
}
