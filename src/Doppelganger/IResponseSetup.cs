using System.Runtime.CompilerServices;

namespace Doppelganger;

/// <summary>
/// The responses of a setup for a member that returns a value; see <see cref="ISetup{TResult, TFunction, TAction, TThrowFunction}"/>.
/// A response without a count answers every matching call. A counted one, such as <c>Returns(503, t =&gt; t.Exactly(3))</c>,
/// answers that many calls and is followed by <c>ThenReturns</c> or <c>ThenThrows</c>; once all its steps are used up, the
/// setup no longer applies and calls fall through to an earlier setup or the mock's default.
/// </summary>
public interface IResponseSetup<TResult, TFunction, TThrowFunction> : ICall
    where TFunction : Delegate
    where TThrowFunction : Delegate
{
    /// <summary>
    /// Returns <paramref name="value"/> from every matching call.
    /// </summary>
    ICompletedSetup Returns(TResult value);

    /// <summary>
    /// Returns the result of <paramref name="valueFunction"/>, called with the arguments of every matching call.
    /// </summary>
    ICompletedSetup ReturnsUsing(TFunction valueFunction);

    /// <summary>
    /// Throws <paramref name="exception"/>, the same instance on every matching call.
    /// </summary>
    ICompletedSetup Throws(Exception exception);

    /// <summary>
    /// Throws a new <typeparamref name="TException"/> on every matching call.
    /// </summary>
    ICompletedSetup Throws<TException>()
        where TException : Exception, new();

    /// <summary>
    /// Throws the exception <paramref name="exceptionFunction"/> makes from the arguments of every matching call.
    /// </summary>
    ICompletedSetup ThrowsUsing(TThrowFunction exceptionFunction);

    /// <summary>
    /// Throws the exception <paramref name="exceptionFunction"/> makes for every matching call.
    /// </summary>
    [OverloadResolutionPriority(1)]
    ICompletedSetup ThrowsUsing(Func<Exception> exceptionFunction);

    /// <summary>
    /// Returns <paramref name="value"/> from the next <paramref name="times"/> matching calls.
    /// </summary>
    ICountedSetup<TResult, TFunction, TThrowFunction> Returns(TResult value, Func<ISetupTimes, Times> times);

    /// <summary>
    /// Returns the result of <paramref name="valueFunction"/> for the next <paramref name="times"/> matching calls.
    /// </summary>
    ICountedSetup<TResult, TFunction, TThrowFunction> ReturnsUsing(TFunction valueFunction, Func<ISetupTimes, Times> times);

    /// <summary>
    /// Throws <paramref name="exception"/> on the next <paramref name="times"/> matching calls.
    /// </summary>
    ICountedSetup<TResult, TFunction, TThrowFunction> Throws(Exception exception, Func<ISetupTimes, Times> times);

    /// <summary>
    /// Throws a new <typeparamref name="TException"/> on the next <paramref name="times"/> matching calls.
    /// </summary>
    ICountedSetup<TResult, TFunction, TThrowFunction> Throws<TException>(Func<ISetupTimes, Times> times)
        where TException : Exception, new();

    /// <summary>
    /// Throws the exception <paramref name="exceptionFunction"/> makes from the arguments of the next
    /// <paramref name="times"/> matching calls.
    /// </summary>
    ICountedSetup<TResult, TFunction, TThrowFunction> ThrowsUsing(TThrowFunction exceptionFunction, Func<ISetupTimes, Times> times);

    /// <summary>
    /// Throws the exception <paramref name="exceptionFunction"/> makes for the next <paramref name="times"/> matching calls.
    /// </summary>
    [OverloadResolutionPriority(1)]
    ICountedSetup<TResult, TFunction, TThrowFunction> ThrowsUsing(Func<Exception> exceptionFunction, Func<ISetupTimes, Times> times);
}
