namespace Doppelganger.Http;

/// <summary>
/// Decides whether a setup or a verification applies to a request. <see cref="object.ToString"/> describes it the way
/// it was written.
/// </summary>
internal interface IRequestMatcher
{
    bool Matches(HttpCall call);
}
