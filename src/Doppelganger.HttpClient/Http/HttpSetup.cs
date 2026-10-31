namespace Doppelganger.Http;

/// <summary>
/// A request setup made in a <c>Setup</c> or <c>Verify</c> lambda: a request matcher and, for a setup, its callback and
/// response.
/// </summary>
internal abstract class HttpSetup(IRequestMatcher matcher)
{
    public IRequestMatcher Matcher { get; } = matcher;

    protected Action<HttpCall>? CallbackAction { get; set; }

    protected Func<HttpCall, HttpResponseMessage>? Response { get; set; }

    /// <summary>
    /// Runs the callback, then makes the response. Exceptions are left to the caller, which faults the task.
    /// </summary>
    public HttpResponseMessage Respond(HttpCall call)
    {
        CallbackAction?.Invoke(call);
        var response = Response!(call);
        response.RequestMessage ??= call.Request;
        return response;
    }

    public override string ToString() => Matcher.ToString()!;
}
