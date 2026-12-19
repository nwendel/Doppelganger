using System.Runtime.CompilerServices;

namespace Doppelganger;

/// <summary>
/// A setup for a member that returns nothing, or a <see cref="Task"/> or <see cref="ValueTask"/> without a result.
/// It is complete as it is, which allows the call; <c>Callback</c>, <c>Throws</c> or <c>ThrowsUsing</c> give it a
/// response. For async members, exceptions are returned as faulted tasks. A step with a count, such as
/// <c>Times(t =&gt; t.Once)</c> or <c>Throws&lt;IOException&gt;(t =&gt; t.Exactly(2))</c>, answers that many calls and is
/// followed by a <c>Then</c> step; once all steps are used up, calls fall through to an earlier setup or the mock's default.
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

    /// <summary>
    /// Lets the next <paramref name="times"/> matching calls run, doing nothing.
    /// </summary>
    ICountedVoidSetup<TAction, TThrowFunction> Times(Func<ISetupTimes, Times> times);

    /// <summary>
    /// Runs <paramref name="callback"/> with the arguments of the next <paramref name="times"/> matching calls.
    /// </summary>
    ICountedVoidSetup<TAction, TThrowFunction> Callback(TAction callback, Func<ISetupTimes, Times> times);

    /// <summary>
    /// Throws <paramref name="exception"/> on the next <paramref name="times"/> matching calls.
    /// </summary>
    ICountedVoidSetup<TAction, TThrowFunction> Throws(Exception exception, Func<ISetupTimes, Times> times);

    /// <summary>
    /// Throws a new <typeparamref name="TException"/> on the next <paramref name="times"/> matching calls.
    /// </summary>
    ICountedVoidSetup<TAction, TThrowFunction> Throws<TException>(Func<ISetupTimes, Times> times)
        where TException : Exception, new();

    /// <summary>
    /// Throws the exception <paramref name="exceptionFunction"/> makes from the arguments of the next
    /// <paramref name="times"/> matching calls.
    /// </summary>
    ICountedVoidSetup<TAction, TThrowFunction> ThrowsUsing(TThrowFunction exceptionFunction, Func<ISetupTimes, Times> times);

    /// <summary>
    /// Throws the exception <paramref name="exceptionFunction"/> makes for the next <paramref name="times"/> matching calls.
    /// </summary>
    [OverloadResolutionPriority(1)]
    ICountedVoidSetup<TAction, TThrowFunction> ThrowsUsing(Func<Exception> exceptionFunction, Func<ISetupTimes, Times> times);
}
