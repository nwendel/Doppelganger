using System.Diagnostics.CodeAnalysis;
using Doppelganger.Generated;
using Doppelganger.Matching;
using Simulacra;

namespace Doppelganger.Setups;

internal sealed class VoidSetup<TAction, TThrowFunction>(Func<CallMatcher> record, object? root, ResultKind kind)
    : CallSetup(record, root, kind), IVoidSetup<TAction, TThrowFunction>, ICountedVoidSetup<TAction, TThrowFunction>
    where TAction : Delegate
    where TThrowFunction : Delegate
{
    protected override Response DefaultResponse => (invocation, arguments) => invocation.CreateValueReturn(Complete(), arguments);

    public ICountedVoidSetup<TAction, TThrowFunction> Times(Func<ISetupTimes, Times> times) => AddResponse(DefaultResponse, times);

    public ICompletedSetup Callback(TAction callback) => AddResponse(CallbackResponse(callback), null);

    public ICountedVoidSetup<TAction, TThrowFunction> Callback(TAction callback, Func<ISetupTimes, Times> times) => AddResponse(CallbackResponse(callback), times);

    public ICompletedSetup Throws(Exception exception) => AddResponse(ExceptionResponse(exception), null);

    public ICountedVoidSetup<TAction, TThrowFunction> Throws(Exception exception, Func<ISetupTimes, Times> times) => AddResponse(ExceptionResponse(exception), times);

    public ICompletedSetup Throws<TException>()
        where TException : Exception, new()
        => AddResponse(ExceptionResponse<TException>(), null);

    public ICountedVoidSetup<TAction, TThrowFunction> Throws<TException>(Func<ISetupTimes, Times> times)
        where TException : Exception, new()
        => AddResponse(ExceptionResponse<TException>(), times);

    public ICompletedSetup ThrowsUsing(TThrowFunction exceptionFunction) => AddResponse(ExceptionResponse(exceptionFunction), null);

    public ICountedVoidSetup<TAction, TThrowFunction> ThrowsUsing(TThrowFunction exceptionFunction, Func<ISetupTimes, Times> times) => AddResponse(ExceptionResponse(exceptionFunction), times);

    public ICompletedSetup ThrowsUsing(Func<Exception> exceptionFunction) => AddResponse(ExceptionResponse(exceptionFunction), null);

    public ICountedVoidSetup<TAction, TThrowFunction> ThrowsUsing(Func<Exception> exceptionFunction, Func<ISetupTimes, Times> times) => AddResponse(ExceptionResponse(exceptionFunction), times);

    public ICountedVoidSetup<TAction, TThrowFunction> ThenTimes(Func<ISetupTimes, Times> times) => Times(times);

    public ICompletedSetup ThenCallback(TAction callback) => Callback(callback);

    public ICountedVoidSetup<TAction, TThrowFunction> ThenCallback(TAction callback, Func<ISetupTimes, Times> times) => Callback(callback, times);

    public ICompletedSetup ThenThrows(Exception exception) => Throws(exception);

    public ICountedVoidSetup<TAction, TThrowFunction> ThenThrows(Exception exception, Func<ISetupTimes, Times> times) => Throws(exception, times);

    public ICompletedSetup ThenThrows<TException>()
        where TException : Exception, new()
        => Throws<TException>();

    public ICountedVoidSetup<TAction, TThrowFunction> ThenThrows<TException>(Func<ISetupTimes, Times> times)
        where TException : Exception, new()
        => Throws<TException>(times);

    public ICompletedSetup ThenThrowsUsing(TThrowFunction exceptionFunction) => ThrowsUsing(exceptionFunction);

    public ICountedVoidSetup<TAction, TThrowFunction> ThenThrowsUsing(TThrowFunction exceptionFunction, Func<ISetupTimes, Times> times) => ThrowsUsing(exceptionFunction, times);

    public ICompletedSetup ThenThrowsUsing(Func<Exception> exceptionFunction) => ThrowsUsing(exceptionFunction);

    public ICountedVoidSetup<TAction, TThrowFunction> ThenThrowsUsing(Func<Exception> exceptionFunction, Func<ISetupTimes, Times> times) => ThrowsUsing(exceptionFunction, times);

    private VoidSetup<TAction, TThrowFunction> AddResponse(Response response, Func<ISetupTimes, Times>? times)
    {
        AddStep(response, times);
        return this;
    }

    private Response CallbackResponse(TAction callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        return (invocation, arguments) => Respond(invocation, arguments, () => Invoke(callback, arguments));
    }

    private Response ExceptionResponse(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        return (invocation, arguments) => Respond(invocation, arguments, () => throw exception);
    }

    private Response ExceptionResponse<TException>()
        where TException : Exception, new()
        => (invocation, arguments) => Respond(invocation, arguments, static () => throw new TException());

    private Response ExceptionResponse(TThrowFunction exceptionFunction)
    {
        ArgumentNullException.ThrowIfNull(exceptionFunction);
        return (invocation, arguments) => Respond(invocation, arguments, () => throw (Exception)Invoke(exceptionFunction, arguments)!);
    }

    private Response ExceptionResponse(Func<Exception> exceptionFunction)
    {
        ArgumentNullException.ThrowIfNull(exceptionFunction);
        return (invocation, arguments) => Respond(invocation, arguments, () => throw exceptionFunction());
    }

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
