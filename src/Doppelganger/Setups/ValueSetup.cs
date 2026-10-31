using System.Diagnostics.CodeAnalysis;
using Doppelganger.Generated;
using Doppelganger.Matching;
using Simulacra;

namespace Doppelganger.Setups;

/// <summary>
/// A setup that returns a value. For async members the value is wrapped in a task, and exceptions become faulted tasks.
/// </summary>
internal class ValueSetup<TResult, TFunction>(Func<CallMatcher> record, object? root, ResultKind kind)
    : CallSetup(record, root, kind), ISetup<TResult, TFunction>, ICompletedSetup
    where TFunction : Delegate
{
    protected override Response? DefaultResponse => null;

    public ICompletedSetup Returns(TResult value)
    {
        SetResponse((invocation, arguments) => invocation.CreateValueReturn(Wrap(value), arguments));
        return this;
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Any exception from the user's function must be surfaced as the configured result")]
    public ICompletedSetup Returns(TFunction valueFunction)
    {
        ArgumentNullException.ThrowIfNull(valueFunction);
        SetResponse((invocation, arguments) =>
        {
            try
            {
                return invocation.CreateValueReturn(Wrap((TResult)Invoke(valueFunction, arguments)!), arguments);
            }
            catch (Exception exception)
            {
                return Fail(invocation, exception);
            }
        });

        return this;
    }

    public ICompletedSetup Throws(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        SetResponse((invocation, _) => Fail(invocation, exception));
        return this;
    }

    private object? Wrap(TResult value) => Kind switch
    {
        ResultKind.Task => Task.FromResult(value),
        ResultKind.ValueTask => new ValueTask<TResult>(value),
        _ => value,
    };

    private IMethodReturn Fail(IMethodInvocation invocation, Exception exception) => Kind switch
    {
        ResultKind.Task => invocation.CreateValueReturn(Task.FromException<TResult>(exception)),
        ResultKind.ValueTask => invocation.CreateValueReturn(new ValueTask<TResult>(Task.FromException<TResult>(exception))),
        _ => invocation.CreateExceptionReturn(exception),
    };
}
