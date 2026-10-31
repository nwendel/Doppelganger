using System.Runtime.CompilerServices;

namespace Doppelganger;

/// <summary>
/// The responses of a setup for a member that returns a value; see <see cref="ISetup{TResult, TFunction, TAction, TThrowFunction}"/>.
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
}
