using Mimics.Behaviors;

namespace Mimics.Tests;

/// <summary>
/// A custom factory, the way a mocking library built on Mimics would expose one.
/// </summary>
public static class Stub
{
    [MimicGenerator]
    public static T Of<T>()
        where T : class
        => Mimic.Create<T>(new DefaultValueBehavior());
}
