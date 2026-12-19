using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Doppelganger.Generated;
using Doppelganger.Matching;
using Simulacra;
using Simulacra.Behaviors;

namespace Doppelganger.Setups;

// Async results are wrapped in tasks and exceptions become faulted tasks
internal class ValueSetup<TResult, TFunction, TAction, TThrowFunction>(Func<CallMatcher> record, object? root, ResultKind kind)
    : CallSetup(record, root, kind), ISetup<TResult, TFunction, TAction, TThrowFunction>, ICallbackSetup<TResult, TFunction, TThrowFunction>,
    ICountedSetup<TResult, TFunction, TThrowFunction>
    where TFunction : Delegate
    where TAction : Delegate
    where TThrowFunction : Delegate
{
    private static readonly MethodInfo _fromResult = typeof(Task).GetMethod(nameof(Task.FromResult))!;
    private static readonly MethodInfo _fromException = typeof(Task).GetMethods().Single(static m => m.Name == nameof(Task.FromException) && m.IsGenericMethod);
    private static readonly DefaultValueBehavior _defaultValues = new();

    // A call with derived generic type arguments may expect a derived result
    private Func<Type, bool> _fitsResult = static _ => true;

    private TAction? _callback;

    protected override Response? DefaultResponse => _callback is null
        ? null
        : (invocation, arguments) => Respond(invocation, arguments, () => _defaultValues.Execute(invocation, static _ => null!).ReturnValue, wrap: false);

    public ICallbackSetup<TResult, TFunction, TThrowFunction> Callback(TAction callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        _callback = callback;
        return this;
    }

    public ICompletedSetup Returns(TResult value) => AddResponse(ValueResponse(value), null);

    public ICountedSetup<TResult, TFunction, TThrowFunction> Returns(TResult value, Func<ISetupTimes, Times> times) => AddResponse(ValueResponse(value), times);

    public ICompletedSetup ReturnsUsing(TFunction valueFunction) => AddResponse(FunctionResponse(valueFunction), null);

    public ICountedSetup<TResult, TFunction, TThrowFunction> ReturnsUsing(TFunction valueFunction, Func<ISetupTimes, Times> times) => AddResponse(FunctionResponse(valueFunction), times);

    public ICompletedSetup Throws(Exception exception) => AddResponse(ExceptionResponse(exception), null);

    public ICountedSetup<TResult, TFunction, TThrowFunction> Throws(Exception exception, Func<ISetupTimes, Times> times) => AddResponse(ExceptionResponse(exception), times);

    public ICompletedSetup Throws<TException>()
        where TException : Exception, new()
        => AddResponse(ExceptionResponse<TException>(), null);

    public ICountedSetup<TResult, TFunction, TThrowFunction> Throws<TException>(Func<ISetupTimes, Times> times)
        where TException : Exception, new()
        => AddResponse(ExceptionResponse<TException>(), times);

    public ICompletedSetup ThrowsUsing(TThrowFunction exceptionFunction) => AddResponse(ExceptionResponse(exceptionFunction), null);

    public ICountedSetup<TResult, TFunction, TThrowFunction> ThrowsUsing(TThrowFunction exceptionFunction, Func<ISetupTimes, Times> times) => AddResponse(ExceptionResponse(exceptionFunction), times);

    public ICompletedSetup ThrowsUsing(Func<Exception> exceptionFunction) => AddResponse(ExceptionResponse(exceptionFunction), null);

    public ICountedSetup<TResult, TFunction, TThrowFunction> ThrowsUsing(Func<Exception> exceptionFunction, Func<ISetupTimes, Times> times) => AddResponse(ExceptionResponse(exceptionFunction), times);

    public ICompletedSetup ThenReturns(TResult value) => Returns(value);

    public ICountedSetup<TResult, TFunction, TThrowFunction> ThenReturns(TResult value, Func<ISetupTimes, Times> times) => Returns(value, times);

    public ICompletedSetup ThenReturnsUsing(TFunction valueFunction) => ReturnsUsing(valueFunction);

    public ICountedSetup<TResult, TFunction, TThrowFunction> ThenReturnsUsing(TFunction valueFunction, Func<ISetupTimes, Times> times) => ReturnsUsing(valueFunction, times);

    public ICompletedSetup ThenThrows(Exception exception) => Throws(exception);

    public ICountedSetup<TResult, TFunction, TThrowFunction> ThenThrows(Exception exception, Func<ISetupTimes, Times> times) => Throws(exception, times);

    public ICompletedSetup ThenThrows<TException>()
        where TException : Exception, new()
        => Throws<TException>();

    public ICountedSetup<TResult, TFunction, TThrowFunction> ThenThrows<TException>(Func<ISetupTimes, Times> times)
        where TException : Exception, new()
        => Throws<TException>(times);

    public ICompletedSetup ThenThrowsUsing(TThrowFunction exceptionFunction) => ThrowsUsing(exceptionFunction);

    public ICountedSetup<TResult, TFunction, TThrowFunction> ThenThrowsUsing(TThrowFunction exceptionFunction, Func<ISetupTimes, Times> times) => ThrowsUsing(exceptionFunction, times);

    public ICompletedSetup ThenThrowsUsing(Func<Exception> exceptionFunction) => ThrowsUsing(exceptionFunction);

    public ICountedSetup<TResult, TFunction, TThrowFunction> ThenThrowsUsing(Func<Exception> exceptionFunction, Func<ISetupTimes, Times> times) => ThrowsUsing(exceptionFunction, times);

    // A fixed value must fit the derived result. A function's result isn't known up front, so it only applies to the
    // setup's own types.
    protected override bool CanRespondTo(MethodInfo method)
    {
        if (Accessors.IsSameMethod(Matcher.Method, method) || !method.IsGenericMethod || !method.GetGenericMethodDefinition().ReturnType.ContainsGenericParameters)
        {
            return true;
        }

        var result = Kind == ResultKind.Value ? method.ReturnType : method.ReturnType.GetGenericArguments()[0];
        return _fitsResult(result);
    }

    private ValueSetup<TResult, TFunction, TAction, TThrowFunction> AddResponse(Response response, Func<ISetupTimes, Times>? times)
    {
        AddStep(response, times);
        return this;
    }

    private Response ValueResponse(TResult value)
    {
        var fits = _fitsResult;
        _fitsResult = type => fits(type) && (value is null || type.IsInstanceOfType(value));
        return (invocation, arguments) => Respond(invocation, arguments, () => value);
    }

    private Response FunctionResponse(TFunction valueFunction)
    {
        ArgumentNullException.ThrowIfNull(valueFunction);
        _fitsResult = static _ => false;
        return (invocation, arguments) => Respond(invocation, arguments, () => Invoke(valueFunction, arguments));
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

    private static Type ResultType(IMethodInvocation invocation) => invocation.Method.ReturnType.GetGenericArguments()[0];

    // wrap is false when the result already has the member's type
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Any exception from the setup's delegates must be surfaced as the configured result")]
    private IMethodReturn Respond(IMethodInvocation invocation, object?[] arguments, Func<object?> result, bool wrap = true)
    {
        try
        {
            if (_callback is not null)
            {
                Invoke(_callback, arguments);
            }

            var value = result();
            return invocation.CreateValueReturn(wrap ? Wrap(invocation, (TResult)value!) : value, arguments);
        }
        catch (Exception exception)
        {
            return Fail(invocation, exception, arguments);
        }
    }

    private object? Wrap(IMethodInvocation invocation, TResult value) => Kind switch
    {
        ResultKind.Task when invocation.Method.ReturnType == typeof(Task<TResult>) => Task.FromResult(value),
        ResultKind.ValueTask when invocation.Method.ReturnType == typeof(ValueTask<TResult>) => new ValueTask<TResult>(value),
        ResultKind.Task => _fromResult.MakeGenericMethod(ResultType(invocation)).Invoke(null, [value]),
        ResultKind.ValueTask => invocation.Method.ReturnType.GetConstructor([ResultType(invocation)])!.Invoke([value]),
        _ => value,
    };

    private IMethodReturn Fail(IMethodInvocation invocation, Exception exception, object?[] arguments)
    {
        if (Kind == ResultKind.Value)
        {
            return invocation.CreateExceptionReturn(exception);
        }

        var faulted = _fromException.MakeGenericMethod(ResultType(invocation)).Invoke(null, [exception])!;
        return invocation.CreateValueReturn(
            Kind == ResultKind.Task ? faulted : invocation.Method.ReturnType.GetConstructor([typeof(Task<>).MakeGenericType(ResultType(invocation))])!.Invoke([faulted]),
            arguments);
    }
}
