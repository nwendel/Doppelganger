using System.Net;
using System.Runtime.CompilerServices;

namespace Doppelganger;

/// <summary>
/// The responses of a request setup; see <see cref="IHttpSetup{TFunction, TAction, TThrowFunction}"/>. Exceptions are
/// returned as faulted tasks, as from a real <see cref="HttpClient"/>. A response without a count answers every matching
/// request. A counted one, such as <c>Returns(HttpStatusCode.ServiceUnavailable, t =&gt; t.Exactly(3))</c>, answers that
/// many requests and is followed by <c>ThenReturns</c> or <c>ThenThrows</c>; once all its responses are used up, the
/// setup no longer applies and requests fall through to an earlier setup or the mock's default.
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

    /// <summary>
    /// Responds to the next <paramref name="times"/> matching requests with <paramref name="statusCode"/> and an empty body.
    /// </summary>
    ICountedHttpSetup<TFunction, TThrowFunction> Returns(HttpStatusCode statusCode, Func<ISetupTimes, Times> times);

    /// <summary>
    /// Responds to the next <paramref name="times"/> matching requests with <paramref name="statusCode"/> and
    /// <paramref name="content"/> as a JSON body.
    /// </summary>
    ICountedHttpSetup<TFunction, TThrowFunction> Returns<TContent>(HttpStatusCode statusCode, TContent content, Func<ISetupTimes, Times> times);

    /// <summary>
    /// Responds with the result of <paramref name="responseFunction"/>, called with the request member's parameters for
    /// the next <paramref name="times"/> matching requests.
    /// </summary>
    [OverloadResolutionPriority(1)]
    ICountedHttpSetup<TFunction, TThrowFunction> ReturnsUsing(TFunction responseFunction, Func<ISetupTimes, Times> times);

    /// <summary>
    /// Responds with the result of <paramref name="responseFunction"/>, called with the next <paramref name="times"/>
    /// matching requests.
    /// </summary>
    ICountedHttpSetup<TFunction, TThrowFunction> ReturnsUsing(Func<HttpRequestMessage, HttpResponseMessage> responseFunction, Func<ISetupTimes, Times> times);

    /// <summary>
    /// Throws <paramref name="exception"/> for the next <paramref name="times"/> matching requests.
    /// </summary>
    ICountedHttpSetup<TFunction, TThrowFunction> Throws(Exception exception, Func<ISetupTimes, Times> times);

    /// <summary>
    /// Throws a new <typeparamref name="TException"/> for the next <paramref name="times"/> matching requests.
    /// </summary>
    ICountedHttpSetup<TFunction, TThrowFunction> Throws<TException>(Func<ISetupTimes, Times> times)
        where TException : Exception, new();

    /// <summary>
    /// Throws the exception <paramref name="exceptionFunction"/> makes from the request member's parameters for the next
    /// <paramref name="times"/> matching requests.
    /// </summary>
    [OverloadResolutionPriority(1)]
    ICountedHttpSetup<TFunction, TThrowFunction> ThrowsUsing(TThrowFunction exceptionFunction, Func<ISetupTimes, Times> times);

    /// <summary>
    /// Throws the exception <paramref name="exceptionFunction"/> makes from the next <paramref name="times"/> matching
    /// requests.
    /// </summary>
    ICountedHttpSetup<TFunction, TThrowFunction> ThrowsUsing(Func<HttpRequestMessage, Exception> exceptionFunction, Func<ISetupTimes, Times> times);

    /// <summary>
    /// Throws the exception <paramref name="exceptionFunction"/> makes for the next <paramref name="times"/> matching
    /// requests.
    /// </summary>
    [OverloadResolutionPriority(1)]
    ICountedHttpSetup<TFunction, TThrowFunction> ThrowsUsing(Func<Exception> exceptionFunction, Func<ISetupTimes, Times> times);
}
