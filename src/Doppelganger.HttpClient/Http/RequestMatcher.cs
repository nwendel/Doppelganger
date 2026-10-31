namespace Doppelganger.Http;

/// <summary>
/// Matches requests by method, URL and, for requests with a body, the body.
/// </summary>
internal sealed class RequestMatcher(HttpMethod method, UrlMatcher url, BodyMatcher? body) : IRequestMatcher
{
    public bool Matches(HttpCall call) => call.Method == method && url.Matches(call) && (body is null || body.Matches(call));

    public override string ToString() => body is null ? $"{method} {url}" : $"{method} {url} {body}";
}
