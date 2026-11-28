using Doppelganger.Matching;

namespace Doppelganger.Http;

internal sealed class SendMatcher(IArgumentMatcher request) : IRequestMatcher
{
    public bool Matches(HttpCall call) => request.Matches(call.Request);

    public override string ToString() => $"Send({request})";
}
