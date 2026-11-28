using System.Diagnostics.CodeAnalysis;
using Simulacra;

namespace Doppelganger.Setups;

internal sealed class MockConstructors<T> : IMockConstructors<T>
    where T : class
{
    public static MockConstructors<T> Instance { get; } = new();
}

[SuppressMessage("StyleCop.CSharp.MaintainabilityRules", "SA1402:FileMayOnlyContainASingleType", Justification = "The receiver and the call it makes belong together")]
internal sealed class ConstructorCall<T>(SimulacrumConstructor constructor) : IConstructorCall<T>
    where T : class
{
    public SimulacrumConstructor Constructor { get; } = constructor;
}
