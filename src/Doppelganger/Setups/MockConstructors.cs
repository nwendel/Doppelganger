using System.Diagnostics.CodeAnalysis;
using Simulacra;

namespace Doppelganger.Setups;

/// <summary>
/// What the constructor lambda of a class mock receives. Generated <c>New</c> members return a <see cref="ConstructorCall{T}"/>.
/// </summary>
internal sealed class MockConstructors<T> : IMockConstructors<T>
    where T : class
{
    public static MockConstructors<T> Instance { get; } = new();
}

/// <summary>
/// The constructor a <c>New</c> member names, with its arguments, for Simulacra.
/// </summary>
[SuppressMessage("StyleCop.CSharp.MaintainabilityRules", "SA1402:FileMayOnlyContainASingleType", Justification = "The receiver and the call it makes belong together")]
internal sealed class ConstructorCall<T>(SimulacrumConstructor constructor) : IConstructorCall<T>
    where T : class
{
    public SimulacrumConstructor Constructor { get; } = constructor;
}
