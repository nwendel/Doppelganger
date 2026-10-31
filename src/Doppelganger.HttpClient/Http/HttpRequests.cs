using Doppelganger.Matching;

namespace Doppelganger.Http;

/// <summary>
/// The requests a <c>Setup</c> or <c>Verify</c> lambda can make. Each one pairs the matchers <see cref="It"/> made with
/// its arguments, in order: the URL is a matcher when it is null, and the body when a matcher is left.
/// </summary>
internal sealed class HttpRequests : IHttpRequests
{
    private readonly List<HttpSetup> _made = [];

    public IReadOnlyList<HttpSetup> Made => _made;

    public IHttpSetup<Func<string, HttpResponseMessage>, Action<string>, Func<string, Exception>> Get(string url)
        => WithoutBody(HttpMethod.Get, url);

    public IHttpSetup<Func<string, HttpResponseMessage>, Action<string>, Func<string, Exception>> Delete(string url)
        => WithoutBody(HttpMethod.Delete, url);

    public IHttpSetup<Func<string, T, HttpResponseMessage>, Action<string, T>, Func<string, T, Exception>> Post<T>(string url, T body)
        => WithBody(HttpMethod.Post, url, body);

    public IHttpSetup<Func<string, T, HttpResponseMessage>, Action<string, T>, Func<string, T, Exception>> Put<T>(string url, T body)
        => WithBody(HttpMethod.Put, url, body);

    public IHttpSetup<Func<string, T, HttpResponseMessage>, Action<string, T>, Func<string, T, Exception>> Patch<T>(string url, T body)
        => WithBody(HttpMethod.Patch, url, body);

    public IHttpSetup<Func<HttpRequestMessage, HttpResponseMessage>, Action<HttpRequestMessage>, Func<HttpRequestMessage, Exception>> Send(HttpRequestMessage request)
    {
        var matchers = MatcherCapture.Take();
        if (request is not null || matchers.Count != 1)
        {
            throw new MockException("Send takes a matcher for the request, such as It.Is<HttpRequestMessage>(m => m.Headers.Authorization == null) or It.IsAny<HttpRequestMessage>().");
        }

        return Make<Func<HttpRequestMessage, HttpResponseMessage>, Action<HttpRequestMessage>, Func<HttpRequestMessage, Exception>>(
            new SendMatcher(matchers[0].Matcher),
            static (function, call) => function(call.Request),
            static (action, call) => action(call.Request),
            static (function, call) => function(call.Request));
    }

    private HttpSetup<Func<string, HttpResponseMessage>, Action<string>, Func<string, Exception>> WithoutBody(HttpMethod method, string url)
    {
        var matchers = MatcherCapture.Take();
        var index = 0;
        var urlMatcher = TakeUrl(url, matchers, ref index);
        CheckAllTaken(matchers, index, method);

        return Make<Func<string, HttpResponseMessage>, Action<string>, Func<string, Exception>>(
            new RequestMatcher(method, urlMatcher, null),
            static (function, call) => function(call.Url),
            static (action, call) => action(call.Url),
            static (function, call) => function(call.Url));
    }

    private HttpSetup<Func<string, T, HttpResponseMessage>, Action<string, T>, Func<string, T, Exception>> WithBody<T>(HttpMethod method, string url, T body)
    {
        var matchers = MatcherCapture.Take();
        var index = 0;
        var urlMatcher = TakeUrl(url, matchers, ref index);
        var bodyMatcher = index < matchers.Count
            ? new BodyMatcher(matchers[index].Matcher, matchers[index++].Type)
            : new BodyMatcher(body, typeof(T));
        CheckAllTaken(matchers, index, method);

        return Make<Func<string, T, HttpResponseMessage>, Action<string, T>, Func<string, T, Exception>>(
            new RequestMatcher(method, urlMatcher, bodyMatcher),
            static (function, call) => function(call.Url, call.ReadBody<T>()),
            static (action, call) => action(call.Url, call.ReadBody<T>()),
            static (function, call) => function(call.Url, call.ReadBody<T>()));
    }

    // A URL is never null, so a null URL is a matcher's placeholder
    private static UrlMatcher TakeUrl(string url, List<CapturedMatcher> matchers, ref int index)
    {
        if (url is not null)
        {
            return new UrlMatcher(url);
        }

        if (matchers.Count == 0 || matchers[0].Type != typeof(string))
        {
            throw new MockException("The URL of a request can't be null. Use It.IsAny<string>() for any URL.");
        }

        return new UrlMatcher(matchers[index++].Matcher);
    }

    private static void CheckAllTaken(List<CapturedMatcher> matchers, int index, HttpMethod method)
    {
        if (index != matchers.Count)
        {
            throw new MockException($"The {method} request was given {matchers.Count} matchers, but takes at most {index}. Write matchers directly as arguments of the request.");
        }
    }

    private HttpSetup<TFunction, TAction, TThrowFunction> Make<TFunction, TAction, TThrowFunction>(
        IRequestMatcher matcher,
        Func<TFunction, HttpCall, HttpResponseMessage> invokeFunction,
        Action<TAction, HttpCall> invokeAction,
        Func<TThrowFunction, HttpCall, Exception> invokeThrowFunction)
        where TFunction : Delegate
        where TAction : Delegate
        where TThrowFunction : Delegate
    {
        var setup = new HttpSetup<TFunction, TAction, TThrowFunction>(matcher, invokeFunction, invokeAction, invokeThrowFunction);
        _made.Add(setup);
        return setup;
    }
}
