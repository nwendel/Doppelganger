using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace Doppelganger.Setups;

internal class StaticMembers(StaticMockEngine engine, Type type) : MockedMembers(engine.Core, engine.Target)
{
    // Must happen before a call is recorded, so recording never runs the real member
    public void Intercept(string name) => engine.Intercept(StaticMockEngine.FindMembers(type, name), named: true);

    // A static extension member's implementation, on its declaring class: exactly that method, not its overloads
    public void Intercept(MethodInfo method) => engine.Intercept([method], named: true);
}

[SuppressMessage("StyleCop.CSharp.MaintainabilityRules", "SA1402:FileMayOnlyContainASingleType", Justification = "Generic and non-generic types with the same name share a file")]
internal sealed class StaticMembers<T>(StaticMockEngine engine, Type type) : StaticMembers(engine, type), IMockedStatics<T>
{
}

// The state of SetupExtension and VerifyExtension lambdas
[SuppressMessage("StyleCop.CSharp.MaintainabilityRules", "SA1402:FileMayOnlyContainASingleType", Justification = "The static mock states share a file")]
internal class StaticExtensions(StaticMockEngine engine, Type type) : StaticMembers(engine, type)
{
    public override string Example => "e => e.Tomorrow.Returns(tomorrow)";
}

[SuppressMessage("StyleCop.CSharp.MaintainabilityRules", "SA1402:FileMayOnlyContainASingleType", Justification = "The static mock states share a file")]
internal sealed class StaticExtensions<T>(StaticMockEngine engine, Type type) : StaticExtensions(engine, type), IMockedStaticExtensions<T>
{
}
