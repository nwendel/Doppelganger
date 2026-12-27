using System.Reflection;
using Simulacra.Behaviors;

namespace Simulacra.Isolation;

// A method whose attributes marked [SimulacrumGenerator] are behaviors: each call runs through them, in the order the
// generator found them, then the method itself. Stands for the method's instances in the invocations it creates.
internal sealed class InterceptedMethod : ISimulacrum
{
    private static readonly AnonymousBehavior _original = new(static (invocation, _) => invocation.CallOriginal());

    private readonly BehaviorPipeline _pipeline;
    private readonly bool _hasOutputs;

    private InterceptedMethod(MethodInfo method, IEnumerable<ISimulacrumBehavior> behaviors)
    {
        _pipeline = new BehaviorPipeline(behaviors.Append(_original));
        _hasOutputs = method.GetParameters().Any(static p => p.ParameterType.IsByRef);
    }

    public IList<ISimulacrumBehavior> Behaviors => _pipeline.Behaviors;

    // Called from a generated module initializer, before any of the method's calls run. Throws when the profiler can't
    // intercept, as the method would otherwise run without its attributes, unnoticed; the module's code then fails to
    // run at all.
    public static void Intercept(MethodInfo method, Type[] attributeTypes)
    {
        var behaviors = attributeTypes.SelectMany(t => method.GetCustomAttributes(t, inherit: false)).Cast<ISimulacrumBehavior>();
        var intercepted = new InterceptedMethod(method, behaviors);
        try
        {
#pragma warning disable CA2000 // Intercepted for the life of the process
            Interception.Intercept(method, intercepted.Handle);
#pragma warning restore CA2000
        }
        catch (IsolationException exception)
        {
            var attributes = string.Join(", ", attributeTypes.Select(static t => $"[{GetAttributeName(t)}]"));
            throw new IsolationException($"{method.DeclaringType}.{method.Name} has {attributes}, but its calls can't be intercepted: {exception.Message}", exception);
        }
    }

    private static string GetAttributeName(Type type)
        => type.Name.EndsWith("Attribute", StringComparison.Ordinal) ? type.Name[..^"Attribute".Length] : type.Name;

    private object? Handle(MethodInfo called, object? instance, object?[] arguments, Func<object?[], object?> next)
    {
        // The invocation keeps the values the call was made with: the hook assigns ref and out arguments from what is
        // left in arguments. For a static method the hooks pass a first argument that is a reference as the instance,
        // for extension methods; it has none.
        var invocation = new MethodInvocation(this, called.IsStatic ? null : instance, called, _hasOutputs ? (object?[])arguments.Clone() : arguments, (_, original) => next(original));
        var result = _pipeline.Execute(invocation);
        if (_hasOutputs)
        {
            for (var i = 0; i < arguments.Length; i++)
            {
                arguments[i] = result.Arguments[i];
            }
        }

        return result.ReturnValue;
    }
}
