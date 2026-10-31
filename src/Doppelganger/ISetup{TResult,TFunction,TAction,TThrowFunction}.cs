namespace Doppelganger;

/// <summary>
/// A setup for a member that returns a value. It is complete once it has a response: <c>Returns</c>,
/// <c>ReturnsUsing</c>, <c>Throws</c> or <c>ThrowsUsing</c>, or a <see cref="Callback"/>, which may be followed by one.
/// For async members, <typeparamref name="TResult"/> is the result of the task: the mock wraps it, and exceptions are
/// returned as faulted tasks.
/// </summary>
/// <typeparam name="TResult">The value the member returns.</typeparam>
/// <typeparam name="TFunction">
/// A delegate with exactly the member's parameters, <c>out</c> and <c>ref</c> included, that returns the result.
/// Whatever it leaves in <c>out</c> and <c>ref</c> parameters reaches the caller.
/// </typeparam>
/// <typeparam name="TAction">A delegate with exactly the member's parameters that returns nothing.</typeparam>
/// <typeparam name="TThrowFunction">A delegate with exactly the member's parameters that returns an exception.</typeparam>
public interface ISetup<TResult, TFunction, TAction, TThrowFunction> : IResponseSetup<TResult, TFunction, TThrowFunction>
    where TFunction : Delegate
    where TAction : Delegate
    where TThrowFunction : Delegate
{
    /// <summary>
    /// Runs <paramref name="callback"/> with the arguments of every matching call, before the response. Without a
    /// response after it, the call returns the default value: null, zero, an empty collection or a completed task.
    /// </summary>
    ICallbackSetup<TResult, TFunction, TThrowFunction> Callback(TAction callback);
}
