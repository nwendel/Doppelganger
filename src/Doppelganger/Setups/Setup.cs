using System.Reflection;
using Doppelganger.Matching;
using Simulacra;

namespace Doppelganger.Setups;

// canRespond is false when a call with derived generic type arguments can't take the response
internal sealed class Setup(CallMatcher matcher, Response response, Func<MethodInfo, bool> canRespond)
{
    public CallMatcher Matcher { get; } = matcher;

    public bool Applies(IMethodInvocation invocation) => Matcher.Matches(invocation) && canRespond(invocation.Method);

    // Fixed out values first, so a delegate can still change them
    public IMethodReturn Respond(IMethodInvocation invocation)
    {
        var arguments = invocation.Arguments.ToArray();
        for (var i = 0; i < arguments.Length; i++)
        {
            if (Matcher.Arguments[i] is OutputMatcher output)
            {
                arguments[i] = output.Value;
            }
        }

        return response(invocation, arguments);
    }
}

// out and ref values left in arguments reach the caller
internal delegate IMethodReturn Response(IMethodInvocation invocation, object?[] arguments);
