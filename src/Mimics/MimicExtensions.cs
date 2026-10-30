using Mimics.Behaviors;

namespace Mimics;

public static class MimicExtensions
{
    /// <summary>
    /// Returns the <see cref="IMimic"/> view of a mimic created through <see cref="Mimic"/>.
    /// </summary>
    public static IMimic AsMimic(this object mimic)
        => mimic as IMimic ?? throw new ArgumentException($"{mimic.GetType().FullName} is not a mimic", nameof(mimic));

    public static T AddBehavior<T>(this T mimic, IMimicBehavior behavior)
        where T : class
    {
        mimic.AsMimic().Behaviors.Add(behavior);
        return mimic;
    }

    public static T AddBehavior<T>(this T mimic, Func<IMethodInvocation, ExecuteNext, IMethodReturn> execute, Func<IMethodInvocation, bool>? appliesTo = null)
        where T : class
        => mimic.AddBehavior(new AnonymousBehavior(execute, appliesTo));

    public static T InsertBehavior<T>(this T mimic, int index, IMimicBehavior behavior)
        where T : class
    {
        mimic.AsMimic().Behaviors.Insert(index, behavior);
        return mimic;
    }
}
