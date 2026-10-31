using Simulacra.Behaviors;

namespace Simulacra.Tests;

/// <summary>
/// A custom factory, the way a mocking library built on Simulacra would expose one.
/// </summary>
public static class Stub
{
    [SimulacrumGenerator]
    public static T Of<T>()
        where T : class
        => Simulacrum.Create<T>(new DefaultValueBehavior());
}
