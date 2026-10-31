using System.Diagnostics.CodeAnalysis;
using Doppelganger.Generated;
using Doppelganger.Matching;
using Simulacra;

namespace Doppelganger.Setups;

/// <summary>
/// A setup that returns nothing, or a task without a result. Exceptions become faulted tasks for async members.
/// </summary>
internal sealed class VoidSetup<TAction, TThrowFunction>(Func<CallMatcher> record, object? root, ResultKind kind)
    : CallSetup(record, root, kind), IVoidSetup<TAction, TThrowFunction>
    where TAction : Delegate
    where TThrowFunction : Delegate
{
    protected override Response? DefaultResponse => (invocation, arguments) => invocation.CreateValueReturn(Complete(), arguments);

    public ICompletedSetup Callback(TAction callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        SetResponse((invocation, arguments) => Respond(invocation, arguments, () => Invoke(callback, arguments)));
        return this;
    }

    public ICompletedSetup Throws(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        SetResponse((invocation, arguments) => Respond(invocation, arguments, () => throw exception));
        return this;
    }

    public ICompletedSetup Throws<TException>()
        where TException : Exception, new()
    {
        SetResponse((invocation, arguments) => Respond(invocation, arguments, static () => throw new TException()));
        return this;
    }

    public ICompletedSetup ThrowsUsing(TThrowFunction exceptionFunction)
    {
        ArgumentNullException.ThrowIfNull(exceptionFunction);
        SetResponse((invocation, arguments) => Respond(invocation, arguments, () => throw (Exception)Invoke(exceptionFunction, arguments)!));
        return this;
    }

    public ICompletedSetup ThrowsUsing(Func<Exception> exceptionFunction)
    {
        ArgumentNullException.ThrowIfNull(exceptionFunction);
        SetResponse((invocation, arguments) => Respond(invocation, arguments, () => throw exceptionFunction()));
        return this;
    }

    // An exception from the setup's delegate, or the one it throws, is the call's result: thrown, or a faulted task
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Any exception from the setup's delegates must be surfaced as the configured result")]
    private IMethodReturn Respond(IMethodInvocation invocation, object?[] arguments, Action action)
    {
        try
        {
            action();
            return invocation.CreateValueReturn(Complete(), arguments);
        }
        catch (Exception exception)
        {
            return Kind switch
            {
                ResultKind.Task => invocation.CreateValueReturn(Task.FromException(exception), arguments),
                ResultKind.ValueTask => invocation.CreateValueReturn(new ValueTask(Task.FromException(exception)), arguments),
                _ => invocation.CreateExceptionReturn(exception),
            };
        }
    }

    private object? Complete() => Kind switch
    {
        ResultKind.Task => Task.CompletedTask,
        ResultKind.ValueTask => ValueTask.CompletedTask,
        _ => null,
    };
}
