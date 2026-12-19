using System.Net;
using System.Runtime.CompilerServices;

namespace Doppelganger;

/// <summary>
/// A request setup whose last response is counted. It is complete: once the count is used up, requests fall through to
/// an earlier setup or the mock's default. A <c>Then</c> response answers the requests after it.
/// </summary>
/// <typeparam name="TFunction">A delegate with the request member's parameters that returns the response.</typeparam>
/// <typeparam name="TThrowFunction">A delegate with the request member's parameters that returns an exception.</typeparam>
public interface ICountedHttpSetup<TFunction, TThrowFunction> : ICompletedSetup
    where TFunction : Delegate
    where TThrowFunction : Delegate
{
    /// <summary>
    /// Responds to every later matching request with <paramref name="statusCode"/> and an empty body.
    /// </summary>
    ICompletedSetup ThenReturns(HttpStatusCode statusCode);

    /// <summary>
    /// Responds to the next <paramref name="times"/> matching requests with <paramref name="statusCode"/> and an empty body.
    /// </summary>
    ICountedHttpSetup<TFunction, TThrowFunction> ThenReturns(HttpStatusCode statusCode, Func<ISetupTimes, Times> times);

    /// <summary>
    /// Responds to every later matching request with <paramref name="statusCode"/> and <paramref name="content"/> as a
    /// JSON body.
    /// </summary>
    ICompletedSetup ThenReturns<TContent>(HttpStatusCode statusCode, TContent content);

    /// <summary>
    /// Responds to the next <paramref name="times"/> matching requests with <paramref name="statusCode"/> and
    /// <paramref name="content"/> as a JSON body.
    /// </summary>
    ICountedHttpSetup<TFunction, TThrowFunction> ThenReturns<TContent>(HttpStatusCode statusCode, TContent content, Func<ISetupTimes, Times> times);

    /// <summary>
    /// Responds with the result of <paramref name="responseFunction"/>, called with the request member's parameters for
    /// every later matching request.
    /// </summary>
    [OverloadResolutionPriority(1)]
    ICompletedSetup ThenReturnsUsing(TFunction responseFunction);

    /// <summary>
    /// Responds with the result of <paramref name="responseFunction"/>, called with every later matching request.
    /// </summary>
    ICompletedSetup ThenReturnsUsing(Func<HttpRequestMessage, HttpResponseMessage> responseFunction);

    /// <summary>
    /// Responds with the result of <paramref name="responseFunction"/>, called with the request member's parameters for
    /// the next <paramref name="times"/> matching requests.
    /// </summary>
    [OverloadResolutionPriority(1)]
    ICountedHttpSetup<TFunction, TThrowFunction> ThenReturnsUsing(TFunction responseFunction, Func<ISetupTimes, Times> times);

    /// <summary>
    /// Responds with the result of <paramref name="responseFunction"/>, called with the next <paramref name="times"/>
    /// matching requests.
    /// </summary>
    ICountedHttpSetup<TFunction, TThrowFunction> ThenReturnsUsing(Func<HttpRequestMessage, HttpResponseMessage> responseFunction, Func<ISetupTimes, Times> times);

    /// <summary>
    /// Throws <paramref name="exception"/> for every later matching request.
    /// </summary>
    ICompletedSetup ThenThrows(Exception exception);

    /// <summary>
    /// Throws <paramref name="exception"/> for the next <paramref name="times"/> matching requests.
    /// </summary>
    ICountedHttpSetup<TFunction, TThrowFunction> ThenThrows(Exception exception, Func<ISetupTimes, Times> times);

    /// <summary>
    /// Throws a new <typeparamref name="TException"/> for every later matching request.
    /// </summary>
    ICompletedSetup ThenThrows<TException>()
        where TException : Exception, new();

    /// <summary>
    /// Throws a new <typeparamref name="TException"/> for the next <paramref name="times"/> matching requests.
    /// </summary>
    ICountedHttpSetup<TFunction, TThrowFunction> ThenThrows<TException>(Func<ISetupTimes, Times> times)
        where TException : Exception, new();

    /// <summary>
    /// Throws the exception <paramref name="exceptionFunction"/> makes from the request member's parameters for every
    /// later matching request.
    /// </summary>
    [OverloadResolutionPriority(1)]
    ICompletedSetup ThenThrowsUsing(TThrowFunction exceptionFunction);

    /// <summary>
    /// Throws the exception <paramref name="exceptionFunction"/> makes from every later matching request.
    /// </summary>
    ICompletedSetup ThenThrowsUsing(Func<HttpRequestMessage, Exception> exceptionFunction);

    /// <summary>
    /// Throws the exception <paramref name="exceptionFunction"/> makes for every later matching request.
    /// </summary>
    [OverloadResolutionPriority(1)]
    ICompletedSetup ThenThrowsUsing(Func<Exception> exceptionFunction);

    /// <summary>
    /// Throws the exception <paramref name="exceptionFunction"/> makes from the request member's parameters for the next
    /// <paramref name="times"/> matching requests.
    /// </summary>
    [OverloadResolutionPriority(1)]
    ICountedHttpSetup<TFunction, TThrowFunction> ThenThrowsUsing(TThrowFunction exceptionFunction, Func<ISetupTimes, Times> times);

    /// <summary>
    /// Throws the exception <paramref name="exceptionFunction"/> makes from the next <paramref name="times"/> matching
    /// requests.
    /// </summary>
    ICountedHttpSetup<TFunction, TThrowFunction> ThenThrowsUsing(Func<HttpRequestMessage, Exception> exceptionFunction, Func<ISetupTimes, Times> times);

    /// <summary>
    /// Throws the exception <paramref name="exceptionFunction"/> makes for the next <paramref name="times"/> matching
    /// requests.
    /// </summary>
    [OverloadResolutionPriority(1)]
    ICountedHttpSetup<TFunction, TThrowFunction> ThenThrowsUsing(Func<Exception> exceptionFunction, Func<ISetupTimes, Times> times);
}
