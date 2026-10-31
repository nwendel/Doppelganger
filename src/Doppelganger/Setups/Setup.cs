using System.Reflection;
using Doppelganger.Matching;
using Simulacra;

namespace Doppelganger.Setups;

/// <summary>
/// A registered setup: a call matcher and the response to calls it matches. <paramref name="canRespond"/> says whether
/// the response fits a matching call, which a call with derived generic type arguments may not.
/// </summary>
internal sealed class Setup(CallMatcher matcher, Response response, Func<MethodInfo, bool> canRespond)
{
    public CallMatcher Matcher { get; } = matcher;

    /// <summary>
    /// Whether the setup responds to <paramref name="invocation"/>: its call matches, and its response fits the call.
    /// </summary>
    public bool Applies(IMethodInvocation invocation) => Matcher.Matches(invocation) && canRespond(invocation.Method);

    /// <summary>
    /// Responds to a matching call. Fixed <c>out</c> values are assigned first, so a delegate can still change them.
    /// </summary>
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

/// <summary>
/// Produces the result of a call from its invocation and its arguments. <c>out</c> and <c>ref</c> values left in
/// the arguments reach the caller.
/// </summary>
internal delegate IMethodReturn Response(IMethodInvocation invocation, object?[] arguments);
