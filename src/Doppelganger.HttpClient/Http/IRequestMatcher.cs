namespace Doppelganger.Http;

// ToString describes the matcher as it was written
internal interface IRequestMatcher
{
    bool Matches(HttpCall call);
}
