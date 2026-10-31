using System.Runtime.CompilerServices;

namespace Doppelganger;

/// <summary>
/// A setup for a request. It is complete once it has a response: <c>Returns</c>, <c>ReturnsUsing</c>, <c>Throws</c> or
/// <c>ThrowsUsing</c>, optionally after a <c>Callback</c>.
/// </summary>
/// <remarks>
/// The delegates of <c>Callback</c>, <c>ReturnsUsing</c> and <c>ThrowsUsing</c> take either the request member's
/// parameters, such as <c>(url, body) => ...</c>, or the <see cref="HttpRequestMessage"/>. A lambda with one untyped
/// parameter gets the member's parameters; write <c>(HttpRequestMessage request) => ...</c> for the request.
/// </remarks>
/// <typeparam name="TFunction">A delegate with the request member's parameters that returns the response.</typeparam>
/// <typeparam name="TAction">A delegate with the request member's parameters that returns nothing.</typeparam>
/// <typeparam name="TThrowFunction">A delegate with the request member's parameters that returns an exception.</typeparam>
public interface IHttpSetup<TFunction, TAction, TThrowFunction> : IHttpResponseSetup<TFunction, TThrowFunction>
    where TFunction : Delegate
    where TAction : Delegate
    where TThrowFunction : Delegate
{
    /// <summary>
    /// Runs <paramref name="callback"/> with the request member's parameters for every matching request, before the
    /// response, which must follow.
    /// </summary>
    [OverloadResolutionPriority(1)]
    IHttpResponseSetup<TFunction, TThrowFunction> Callback(TAction callback);

    /// <summary>
    /// Runs <paramref name="callback"/> with every matching request, before the response, which must follow.
    /// </summary>
    IHttpResponseSetup<TFunction, TThrowFunction> Callback(Action<HttpRequestMessage> callback);
}
