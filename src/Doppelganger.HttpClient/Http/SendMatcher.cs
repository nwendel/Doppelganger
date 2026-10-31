using Doppelganger.Matching;

namespace Doppelganger.Http;

/// <summary>
/// Matches requests with a matcher for the whole <see cref="HttpRequestMessage"/>.
/// </summary>
internal sealed class SendMatcher(IArgumentMatcher request) : IRequestMatcher
{
    public bool Matches(HttpCall call) => request.Matches(call.Request);

    public override string ToString() => $"Send({request})";
}
