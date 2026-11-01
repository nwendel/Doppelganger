using Doppelganger.Matching;

namespace Doppelganger.Http;

/// <summary>
/// Matches a request's absolute URL: a plain URL or <c>Not(url)</c>, resolved against the client's base address when it
/// is relative, or another matcher, which gets the absolute URL.
/// </summary>
internal sealed class UrlMatcher
{
    private readonly string? _url;
    private readonly IArgumentMatcher? _matcher;
    private readonly bool _negated;

    public UrlMatcher(string url) => _url = url;

    public UrlMatcher(IArgumentMatcher matcher)
    {
        // Not("health") resolves like a plain URL, and matches any other
        if (matcher is NotMatcher { Value: string url })
        {
            _url = url;
            _negated = true;
        }
        else
        {
            _matcher = matcher;
        }
    }

    public bool Matches(HttpCall call)
        => _url is not null
            ? string.Equals(Resolve(_url, call.BaseAddress), call.Url, StringComparison.Ordinal) != _negated
            : _matcher!.Matches(call.Url);

    public override string ToString() => _url is null ? _matcher!.ToString()! : _negated ? $"Not({_url})" : _url;

    private static string Resolve(string url, Uri? baseAddress)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out var absolute) && (absolute.Scheme == Uri.UriSchemeHttp || absolute.Scheme == Uri.UriSchemeHttps))
        {
            return absolute.AbsoluteUri;
        }

        return baseAddress is not null && Uri.TryCreate(baseAddress, url, out var resolved) ? resolved.AbsoluteUri : url;
    }
}
