using Doppelganger.Matching;

namespace Doppelganger.Http;

/// <summary>
/// Matches a request's absolute URL: a plain URL, resolved against the client's base address when it is relative, or a
/// matcher, which gets the absolute URL.
/// </summary>
internal sealed class UrlMatcher
{
    private readonly string? _url;
    private readonly IArgumentMatcher? _matcher;

    public UrlMatcher(string url) => _url = url;

    public UrlMatcher(IArgumentMatcher matcher)
    {
        // It.Is("users") is the same as "users", and resolves too
        if (matcher is ValueMatcher { Value: string url })
        {
            _url = url;
        }
        else
        {
            _matcher = matcher;
        }
    }

    public bool Matches(HttpCall call)
        => _url is not null
            ? string.Equals(Resolve(_url, call.BaseAddress), call.Url, StringComparison.Ordinal)
            : _matcher!.Matches(call.Url);

    public override string ToString() => _url ?? _matcher!.ToString()!;

    private static string Resolve(string url, Uri? baseAddress)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out var absolute) && (absolute.Scheme == Uri.UriSchemeHttp || absolute.Scheme == Uri.UriSchemeHttps))
        {
            return absolute.AbsoluteUri;
        }

        return baseAddress is not null && Uri.TryCreate(baseAddress, url, out var resolved) ? resolved.AbsoluteUri : url;
    }
}
