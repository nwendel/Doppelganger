using System.Runtime.CompilerServices;

namespace Doppelganger;

/// <summary>
/// A setup for a member that returns nothing, or a <see cref="Task"/> or <see cref="ValueTask"/> without a result.
/// It is complete as it is, which allows the call; <see cref="Callback"/>, <c>Throws</c> or <c>ThrowsUsing</c> give it a
/// response. For async members, exceptions are returned as faulted tasks.
/// </summary>
/// <typeparam name="TAction">A delegate with exactly the member's parameters, <c>out</c> and <c>ref</c> included.</typeparam>
/// <typeparam name="TThrowFunction">A delegate with exactly the member's parameters that returns an exception.</typeparam>
public interface IVoidSetup<TAction, TThrowFunction> : ICall, ICompletedSetup
    where TAction : Delegate
    where TThrowFunction : Delegate
{
    /// <summary>
    /// Runs <paramref name="callback"/> with the arguments of every matching call.
    /// </summary>
    ICompletedSetup Callback(TAction callback);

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
