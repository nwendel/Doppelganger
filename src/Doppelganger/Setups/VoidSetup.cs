using System.Diagnostics.CodeAnalysis;
using Doppelganger.Generated;
using Doppelganger.Matching;
using Simulacra;

namespace Doppelganger.Setups;

/// <summary>
/// A setup that returns nothing, or a task without a result. Exceptions become faulted tasks for async members.
/// </summary>
internal sealed class VoidSetup<TAction>(Func<CallMatcher> record, object? root, ResultKind kind)
    : CallSetup(record, root, kind), IVoidSetup<TAction>
    where TAction : Delegate
{
    protected override Response? DefaultResponse => (invocation, arguments) => invocation.CreateValueReturn(Complete(), arguments);

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Any exception from the user's callback must be surfaced as the configured result")]
    public ICompletedSetup Callback(TAction callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        SetResponse((invocation, arguments) =>
        {
            try
            {
                Invoke(callback, arguments);
                return invocation.CreateValueReturn(Complete(), arguments);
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

    private object? Complete() => Kind switch
    {
        ResultKind.Task => Task.CompletedTask,
        ResultKind.ValueTask => ValueTask.CompletedTask,
        _ => null,
    };

    private IMethodReturn Fail(IMethodInvocation invocation, Exception exception) => Kind switch
    {
        ResultKind.Task => invocation.CreateValueReturn(Task.FromException(exception)),
        ResultKind.ValueTask => invocation.CreateValueReturn(new ValueTask(Task.FromException(exception))),
        _ => invocation.CreateExceptionReturn(exception),
    };
}
