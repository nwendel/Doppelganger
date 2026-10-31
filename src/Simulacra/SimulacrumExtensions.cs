using Simulacra.Behaviors;

namespace Simulacra;

public static class SimulacrumExtensions
{
    /// <summary>
    /// Returns the <see cref="ISimulacrum"/> view of a simulacrum created through <see cref="Simulacrum"/>.
    /// </summary>
    public static ISimulacrum AsSimulacrum(this object simulacrum)
        => simulacrum as ISimulacrum ?? throw new ArgumentException($"{simulacrum.GetType().FullName} is not a simulacrum", nameof(simulacrum));

    public static T AddBehavior<T>(this T simulacrum, ISimulacrumBehavior behavior)
        where T : class
    {
        simulacrum.AsSimulacrum().Behaviors.Add(behavior);
        return simulacrum;
    }

    public static T AddBehavior<T>(this T simulacrum, Func<IMethodInvocation, ExecuteNext, IMethodReturn> execute, Func<IMethodInvocation, bool>? appliesTo = null)
        where T : class
        => simulacrum.AddBehavior(new AnonymousBehavior(execute, appliesTo));

    public static T InsertBehavior<T>(this T simulacrum, int index, ISimulacrumBehavior behavior)
        where T : class
    {
        simulacrum.AsSimulacrum().Behaviors.Insert(index, behavior);
        return simulacrum;
    }
}
