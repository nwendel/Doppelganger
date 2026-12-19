using System.Runtime.CompilerServices;

namespace Doppelganger;

/// <summary>
/// A setup for a member that returns nothing, whose last step is counted. It is complete: once the count is used up,
/// calls fall through to an earlier setup or the mock's default. A <c>Then</c> step answers the calls after it.
/// </summary>
public interface ICountedVoidSetup<TAction, TThrowFunction> : ICompletedSetup
    where TAction : Delegate
    where TThrowFunction : Delegate
{
    /// <summary>
    /// Lets the next <paramref name="times"/> matching calls run, doing nothing.
    /// </summary>
    ICountedVoidSetup<TAction, TThrowFunction> ThenTimes(Func<ISetupTimes, Times> times);

    /// <summary>
    /// Runs <paramref name="callback"/> with the arguments of every later matching call.
    /// </summary>
    ICompletedSetup ThenCallback(TAction callback);

    /// <summary>
    /// Runs <paramref name="callback"/> with the arguments of the next <paramref name="times"/> matching calls.
    /// </summary>
    ICountedVoidSetup<TAction, TThrowFunction> ThenCallback(TAction callback, Func<ISetupTimes, Times> times);

    /// <summary>
    /// Throws <paramref name="exception"/> on every later matching call.
    /// </summary>
    ICompletedSetup ThenThrows(Exception exception);

    /// <summary>
    /// Throws <paramref name="exception"/> on the next <paramref name="times"/> matching calls.
    /// </summary>
    ICountedVoidSetup<TAction, TThrowFunction> ThenThrows(Exception exception, Func<ISetupTimes, Times> times);

    /// <summary>
    /// Throws a new <typeparamref name="TException"/> on every later matching call.
    /// </summary>
    ICompletedSetup ThenThrows<TException>()
        where TException : Exception, new();

    /// <summary>
    /// Throws a new <typeparamref name="TException"/> on the next <paramref name="times"/> matching calls.
    /// </summary>
    ICountedVoidSetup<TAction, TThrowFunction> ThenThrows<TException>(Func<ISetupTimes, Times> times)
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
    ICountedVoidSetup<TAction, TThrowFunction> ThenThrowsUsing(TThrowFunction exceptionFunction, Func<ISetupTimes, Times> times);

    /// <summary>
    /// Throws the exception <paramref name="exceptionFunction"/> makes for the next <paramref name="times"/> matching calls.
    /// </summary>
    [OverloadResolutionPriority(1)]
    ICountedVoidSetup<TAction, TThrowFunction> ThenThrowsUsing(Func<Exception> exceptionFunction, Func<ISetupTimes, Times> times);
}
