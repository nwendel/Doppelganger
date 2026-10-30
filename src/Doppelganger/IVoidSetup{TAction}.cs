namespace Doppelganger;

/// <summary>
/// A setup for a member that returns nothing, or a <see cref="Task"/> or <see cref="ValueTask"/> without a result.
/// It is complete as it is, which allows the call; <see cref="Callback"/> or <see cref="Throws"/> give it a response.
/// </summary>
/// <typeparam name="TAction">A delegate with exactly the member's parameters, <c>out</c> and <c>ref</c> included.</typeparam>
public interface IVoidSetup<TAction> : ICall, ICompletedSetup
    where TAction : Delegate
{
    ICompletedSetup Callback(TAction callback);

    ICompletedSetup Throws(Exception exception);
}
