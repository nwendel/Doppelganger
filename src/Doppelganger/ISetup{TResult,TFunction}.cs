namespace Doppelganger;

/// <summary>
/// A setup for a member that returns a value. It is complete once it has <c>Returns</c> or <see cref="Throws"/>.
/// For async members, <typeparamref name="TResult"/> is the result of the task: the mock wraps it, and
/// <see cref="Throws"/> returns a faulted task.
/// </summary>
/// <typeparam name="TResult">The value the member returns.</typeparam>
/// <typeparam name="TFunction">
/// A delegate with exactly the member's parameters, <c>out</c> and <c>ref</c> included, that returns the result.
/// Whatever it leaves in <c>out</c> and <c>ref</c> parameters reaches the caller.
/// </typeparam>
public interface ISetup<TResult, TFunction> : ICall
    where TFunction : Delegate
{
    ICompletedSetup Returns(TResult value);

    ICompletedSetup Returns(TFunction valueFunction);

    ICompletedSetup Throws(Exception exception);
}
