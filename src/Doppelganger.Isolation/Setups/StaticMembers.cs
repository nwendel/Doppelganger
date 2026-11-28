using System.Diagnostics.CodeAnalysis;

namespace Doppelganger.Setups;

internal class StaticMembers(MockCore core, object owner, Action<string> intercept) : MockedMembers(core, owner)
{
    // Must happen before a call is recorded, so recording never runs the real member
    public void Intercept(string name) => intercept(name);
}

[SuppressMessage("StyleCop.CSharp.MaintainabilityRules", "SA1402:FileMayOnlyContainASingleType", Justification = "Generic and non-generic types with the same name share a file")]
internal sealed class StaticMembers<T>(MockCore core, object owner, Action<string> intercept) : StaticMembers(core, owner, intercept), IStaticMembers<T>
{
}
