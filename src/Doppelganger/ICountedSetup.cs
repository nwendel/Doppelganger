using System.Runtime.CompilerServices;

namespace Doppelganger;

/// <summary>
/// A setup for a member that returns a value, whose last response is counted. It is complete: once the count is used
/// up, calls fall through to an earlier setup or the mock's default. A <c>Then</c> response answers the calls after it.
/// </summary>
public interface ICountedSetup<TResult, TFunction, TThrowFunction> : ICompletedSetup
    where TFunction : Delegate
    where TThrowFunction : Delegate
{
    /// <summary>
    /// Returns <paramref name="value"/> from every later matching call.
    /// </summary>
    ICompletedSetup ThenReturns(TResult value);

    /// <summary>
    /// Returns <paramref name="value"/> from the next <paramref name="times"/> matching calls.
    /// </summary>
    ICountedSetup<TResult, TFunction, TThrowFunction> ThenReturns(TResult value, Func<ISetupTimes, Times> times);

    /// <summary>
    /// Returns the result of <paramref name="valueFunction"/>, called with the arguments of every later matching call.
    /// </summary>
    ICompletedSetup ThenReturnsUsing(TFunction valueFunction);

    /// <summary>
    /// Returns the result of <paramref name="valueFunction"/> for the next <paramref name="times"/> matching calls.
    /// </summary>
    ICountedSetup<TResult, TFunction, TThrowFunction> ThenReturnsUsing(TFunction valueFunction, Func<ISetupTimes, Times> times);

    /// <summary>
    /// Throws <paramref name="exception"/> on every later matching call.
    /// </summary>
    ICompletedSetup ThenThrows(Exception exception);

    /// <summary>
    /// Throws <paramref name="exception"/> on the next <paramref name="times"/> matching calls.
    /// </summary>
    ICountedSetup<TResult, TFunction, TThrowFunction> ThenThrows(Exception exception, Func<ISetupTimes, Times> times);

    /// <summary>
    /// Throws a new <typeparamref name="TException"/> on every later matching call.
    /// </summary>
    ICompletedSetup ThenThrows<TException>()
        where TException : Exception, new();

    /// <summary>
    /// Throws a new <typeparamref name="TException"/> on the next <paramref name="times"/> matching calls.
    /// </summary>
    ICountedSetup<TResult, TFunction, TThrowFunction> ThenThrows<TException>(Func<ISetupTimes, Times> times)
        where TException : Exception, new();

    /// <summary>
    /// Throws the exception <paramref name="exceptionFunction"/> makes from the arguments of every later matching call.
    /// </summary>
    ICompletedSetup ThenThrowsUsing(TThrowFunction exceptionFunction);

    /// <summary>
    /// Throws the exception <paramref name="exceptionFunction"/> makes for every later matching call.
    /// </summary>
    [OverloadResolutionPriority(1)]
    ICompletedSetup ThenThrowsUsing(Func<Exception> exceptionFunction);

    /// <summary>
    /// Throws the exception <paramref name="exceptionFunction"/> makes from the arguments of the next
    /// <paramref name="times"/> matching calls.
    /// </summary>
    ICountedSetup<TResult, TFunction, TThrowFunction> ThenThrowsUsing(TThrowFunction exceptionFunction, Func<ISetupTimes, Times> times);

    /// <summary>
    /// Throws the exception <paramref name="exceptionFunction"/> makes for the next <paramref name="times"/> matching calls.
    /// </summary>
    [OverloadResolutionPriority(1)]
    ICountedSetup<TResult, TFunction, TThrowFunction> ThenThrowsUsing(Func<Exception> exceptionFunction, Func<ISetupTimes, Times> times);
}
