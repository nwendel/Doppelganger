using System.Net;
using System.Runtime.CompilerServices;

namespace Doppelganger;

/// <summary>
/// The responses of a request setup; see <see cref="IHttpSetup{TFunction, TAction, TThrowFunction}"/>. Exceptions are
/// returned as faulted tasks, as from a real <see cref="HttpClient"/>.
/// </summary>
/// <typeparam name="TFunction">A delegate with the request member's parameters that returns the response.</typeparam>
/// <typeparam name="TThrowFunction">A delegate with the request member's parameters that returns an exception.</typeparam>
public interface IHttpResponseSetup<TFunction, TThrowFunction> : ICall
    where TFunction : Delegate
    where TThrowFunction : Delegate
{
    /// <summary>
    /// Responds to every matching request with <paramref name="statusCode"/> and an empty body.
    /// </summary>
    ICompletedSetup Returns(HttpStatusCode statusCode);

    /// <summary>
    /// Responds to every matching request with <paramref name="statusCode"/> and <paramref name="content"/> as a JSON body.
    /// </summary>
    ICompletedSetup Returns<TContent>(HttpStatusCode statusCode, TContent content);

    /// <summary>
    /// Responds with the result of <paramref name="responseFunction"/>, called with the request member's parameters for
    /// every matching request, so each response is new. Use it for anything <c>Returns</c> doesn't cover, such as text,
    /// streams or headers.
    /// </summary>
    [OverloadResolutionPriority(1)]
    ICompletedSetup ReturnsUsing(TFunction responseFunction);

    /// <summary>
    /// Responds with the result of <paramref name="responseFunction"/>, called with every matching request.
    /// </summary>
    ICompletedSetup ReturnsUsing(Func<HttpRequestMessage, HttpResponseMessage> responseFunction);

    /// <summary>
    /// Throws <paramref name="exception"/>, the same instance for every matching request.
    /// </summary>
    ICompletedSetup Throws(Exception exception);

    /// <summary>
    /// Throws a new <typeparamref name="TException"/> for every matching request.
    /// </summary>
    ICompletedSetup Throws<TException>()
        where TException : Exception, new();

    /// <summary>
    /// Throws the exception <paramref name="exceptionFunction"/> makes from the request member's parameters.
    /// </summary>
    [OverloadResolutionPriority(1)]
    ICompletedSetup ThrowsUsing(TThrowFunction exceptionFunction);

    /// <summary>
    /// Throws the exception <paramref name="exceptionFunction"/> makes from every matching request.
    /// </summary>
    ICompletedSetup ThrowsUsing(Func<HttpRequestMessage, Exception> exceptionFunction);

    /// <summary>
    /// Throws the exception <paramref name="exceptionFunction"/> makes for every matching request.
    /// </summary>
    [OverloadResolutionPriority(1)]
    ICompletedSetup ThrowsUsing(Func<Exception> exceptionFunction);
}
