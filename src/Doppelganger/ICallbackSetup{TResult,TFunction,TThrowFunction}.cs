namespace Doppelganger;

/// <summary>
/// A setup with a <c>Callback</c>. It is complete, and returns the default value, unless a response follows.
/// </summary>
public interface ICallbackSetup<TResult, TFunction, TThrowFunction> : IResponseSetup<TResult, TFunction, TThrowFunction>, ICompletedSetup
    where TFunction : Delegate
    where TThrowFunction : Delegate
{
}
