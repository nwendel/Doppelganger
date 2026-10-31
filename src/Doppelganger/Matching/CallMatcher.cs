using System.Reflection;
using Simulacra;

namespace Doppelganger.Matching;

/// <summary>
/// Matches calls to one member with arguments that satisfy one matcher each.
/// </summary>
internal sealed class CallMatcher
{
    public CallMatcher(MethodInfo method, IReadOnlyList<IArgumentMatcher> arguments)
    {
        if (arguments.Count != method.GetParameters().Length)
        {
            throw new MockException($"{method.Name} takes {method.GetParameters().Length} arguments but {arguments.Count} matchers were given.");
        }

        Method = method;
        Arguments = arguments;
    }

    public MethodInfo Method { get; }

    public IReadOnlyList<IArgumentMatcher> Arguments { get; }

    public bool Matches(IMethodInvocation invocation)
    {
        if (!Accessors.IsSameOrDerivedMethod(Method, invocation.Method))
        {
            return false;
        }

        for (var i = 0; i < Arguments.Count; i++)
        {
            if (!Arguments[i].Matches(invocation.Arguments[i]))
            {
                return false;
            }
        }

        return true;
    }

    public override string ToString() => Formatting.Call(Method, Arguments.Select(static a => a.ToString()!).ToArray());

    public static string Describe(IMethodInvocation invocation)
        => Formatting.Call(invocation.Method, invocation.Arguments.Select(Formatting.Value).ToArray());
}
