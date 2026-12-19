using System.Reflection;
using Doppelganger.Matching;
using Simulacra;

namespace Doppelganger.Setups;

// canRespond is false when a call with derived generic type arguments can't take the response. Counted steps answer
// their calls in order; once the last one is used up, the setup no longer applies.
internal sealed class Setup(CallMatcher matcher, IReadOnlyList<Step> steps, Func<MethodInfo, bool> canRespond)
{
    private readonly Lock _lock = new();
    private int _step;
    private int _calls;

    public CallMatcher Matcher { get; } = matcher;

    public bool IsUsedUp
    {
        get
        {
            lock (_lock)
            {
                return _step == steps.Count;
            }
        }
    }

    public bool Applies(IMethodInvocation invocation) => Matcher.Matches(invocation) && canRespond(invocation.Method);

    // Null once the setup is used up
    public IMethodReturn? TryRespond(IMethodInvocation invocation)
    {
        Response response;
        lock (_lock)
        {
            if (_step == steps.Count)
            {
                return null;
            }

            var step = steps[_step];
            response = step.Response;
            if (step.Count is { } count && ++_calls == count)
            {
                _step++;
                _calls = 0;
            }
        }

        // Fixed out values first, so a delegate can still change them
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
