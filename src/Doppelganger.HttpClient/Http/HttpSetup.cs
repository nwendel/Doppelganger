using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Mime;
using System.Text;
using System.Text.Json;

namespace Doppelganger.Http;

internal abstract class HttpSetup(IRequestMatcher matcher)
{
    public IRequestMatcher Matcher { get; } = matcher;

    protected Action<HttpCall>? CallbackAction { get; set; }

    protected Func<HttpCall, HttpResponseMessage>? Response { get; set; }

    // Exceptions are left to the caller, which faults the task
    public HttpResponseMessage Respond(HttpCall call)
    {
        CallbackAction?.Invoke(call);
        var response = Response!(call);
        response.RequestMessage ??= call.Request;
        return response;
    }

    public override string ToString() => Matcher.ToString()!;
}

[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Responses are handed to the client, which owns them")]
[SuppressMessage("StyleCop.CSharp.MaintainabilityRules", "SA1402:FileMayOnlyContainASingleType", Justification = "Generic and non-generic types with the same name share a file")]
internal sealed class HttpSetup<TFunction, TAction, TThrowFunction>(
    IRequestMatcher matcher,
    Func<TFunction, HttpCall, HttpResponseMessage> invokeFunction,
    Action<TAction, HttpCall> invokeAction,
    Func<TThrowFunction, HttpCall, Exception> invokeThrowFunction)
    : HttpSetup(matcher), IHttpSetup<TFunction, TAction, TThrowFunction>, ICompletedSetup
    where TFunction : Delegate
    where TAction : Delegate
    where TThrowFunction : Delegate
{
    public IHttpResponseSetup<TFunction, TThrowFunction> Callback(TAction callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        CallbackAction = call => invokeAction(callback, call);
        return this;
    }

    public IHttpResponseSetup<TFunction, TThrowFunction> Callback(Action<HttpRequestMessage> callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        CallbackAction = call => callback(call.Request);
        return this;
    }

    public ICompletedSetup Returns(HttpStatusCode statusCode)
        => Respond(_ => new HttpResponseMessage(statusCode));

    public ICompletedSetup Returns<TContent>(HttpStatusCode statusCode, TContent content)
    {
        var json = JsonSerializer.Serialize(content, HttpJson.Options);
        return Respond(_ => new HttpResponseMessage(statusCode)
        {
            Content = new StringContent(json, Encoding.UTF8, MediaTypeNames.Application.Json),
        });
    }

    public ICompletedSetup ReturnsUsing(TFunction responseFunction)
    {
        ArgumentNullException.ThrowIfNull(responseFunction);
        return Respond(call => invokeFunction(responseFunction, call));
    }

    public ICompletedSetup ReturnsUsing(Func<HttpRequestMessage, HttpResponseMessage> responseFunction)
    {
        ArgumentNullException.ThrowIfNull(responseFunction);
        return Respond(call => responseFunction(call.Request));
    }

    public ICompletedSetup Throws(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        return Respond(_ => throw exception);
    }

    public ICompletedSetup Throws<TException>()
        where TException : Exception, new()
        => Respond(_ => throw new TException());

    public ICompletedSetup ThrowsUsing(TThrowFunction exceptionFunction)
    {
        ArgumentNullException.ThrowIfNull(exceptionFunction);
        return Respond(call => throw invokeThrowFunction(exceptionFunction, call));
    }

    public ICompletedSetup ThrowsUsing(Func<HttpRequestMessage, Exception> exceptionFunction)
    {
        ArgumentNullException.ThrowIfNull(exceptionFunction);
        return Respond(call => throw exceptionFunction(call.Request));
    }

    public ICompletedSetup ThrowsUsing(Func<Exception> exceptionFunction)
    {
        ArgumentNullException.ThrowIfNull(exceptionFunction);
        return Respond(_ => throw exceptionFunction());
    }

    private HttpSetup<TFunction, TAction, TThrowFunction> Respond(Func<HttpCall, HttpResponseMessage> response)
    {
        Response = response;
        return this;
    }
}
