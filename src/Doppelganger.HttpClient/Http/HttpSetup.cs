using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Mime;
using System.Text;
using System.Text.Json;

namespace Doppelganger.Http;

// Counted responses answer their requests in order; once the last one is used up, the setup no longer applies
internal abstract class HttpSetup(IRequestMatcher matcher)
{
    private readonly Lock _lock = new();
    private readonly List<Step> _steps = [];
    private int _step;
    private int _calls;

    public IRequestMatcher Matcher { get; } = matcher;

    protected Action<HttpCall>? CallbackAction { get; set; }

    // Null once the setup is used up. Exceptions are left to the caller, which faults the task.
    public HttpResponseMessage? TryRespond(HttpCall call)
    {
        Func<HttpCall, HttpResponseMessage> response;
        lock (_lock)
        {
            if (_step == _steps.Count)
            {
                return null;
            }

            var step = _steps[_step];
            response = step.Response;
            if (step.Count is { } count && ++_calls == count)
            {
                _step++;
                _calls = 0;
            }
        }

        CallbackAction?.Invoke(call);
        var message = response(call);
        message.RequestMessage ??= call.Request;
        return message;
    }

    public override string ToString() => Matcher.ToString()!;

    protected void AddStep(Func<HttpCall, HttpResponseMessage> response, Func<ISetupTimes, Times>? times)
    {
        if (_steps.Count > 0 && _steps[^1].Count is null)
        {
            throw new MockException("A response without a count answers every request, so nothing can follow it.");
        }

        _steps.Add(new Step(response, times is null ? null : Times.Count(times)));
    }

    // Count is null for a response that answers every request
    private sealed record Step(Func<HttpCall, HttpResponseMessage> Response, int? Count);
}

[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Responses are handed to the client, which owns them")]
[SuppressMessage("StyleCop.CSharp.MaintainabilityRules", "SA1402:FileMayOnlyContainASingleType", Justification = "Generic and non-generic types with the same name share a file")]
internal sealed class HttpSetup<TFunction, TAction, TThrowFunction>(
    IRequestMatcher matcher,
    Func<TFunction, HttpCall, HttpResponseMessage> invokeFunction,
    Action<TAction, HttpCall> invokeAction,
    Func<TThrowFunction, HttpCall, Exception> invokeThrowFunction)
    : HttpSetup(matcher), IHttpSetup<TFunction, TAction, TThrowFunction>, ICountedHttpSetup<TFunction, TThrowFunction>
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

    public ICompletedSetup Returns(HttpStatusCode statusCode) => Respond(StatusResponse(statusCode), null);

    public ICountedHttpSetup<TFunction, TThrowFunction> Returns(HttpStatusCode statusCode, Func<ISetupTimes, Times> times) => Respond(StatusResponse(statusCode), times);

    public ICompletedSetup Returns<TContent>(HttpStatusCode statusCode, TContent content) => Respond(JsonResponse(statusCode, content), null);

    public ICountedHttpSetup<TFunction, TThrowFunction> Returns<TContent>(HttpStatusCode statusCode, TContent content, Func<ISetupTimes, Times> times) => Respond(JsonResponse(statusCode, content), times);

    public ICompletedSetup ReturnsUsing(TFunction responseFunction) => Respond(FunctionResponse(responseFunction), null);

    public ICountedHttpSetup<TFunction, TThrowFunction> ReturnsUsing(TFunction responseFunction, Func<ISetupTimes, Times> times) => Respond(FunctionResponse(responseFunction), times);

    public ICompletedSetup ReturnsUsing(Func<HttpRequestMessage, HttpResponseMessage> responseFunction) => Respond(FunctionResponse(responseFunction), null);

    public ICountedHttpSetup<TFunction, TThrowFunction> ReturnsUsing(Func<HttpRequestMessage, HttpResponseMessage> responseFunction, Func<ISetupTimes, Times> times) => Respond(FunctionResponse(responseFunction), times);

    public ICompletedSetup Throws(Exception exception) => Respond(ExceptionResponse(exception), null);

    public ICountedHttpSetup<TFunction, TThrowFunction> Throws(Exception exception, Func<ISetupTimes, Times> times) => Respond(ExceptionResponse(exception), times);

    public ICompletedSetup Throws<TException>()
        where TException : Exception, new()
        => Respond(ExceptionResponse<TException>(), null);

    public ICountedHttpSetup<TFunction, TThrowFunction> Throws<TException>(Func<ISetupTimes, Times> times)
        where TException : Exception, new()
        => Respond(ExceptionResponse<TException>(), times);

    public ICompletedSetup ThrowsUsing(TThrowFunction exceptionFunction) => Respond(ExceptionResponse(exceptionFunction), null);

    public ICountedHttpSetup<TFunction, TThrowFunction> ThrowsUsing(TThrowFunction exceptionFunction, Func<ISetupTimes, Times> times) => Respond(ExceptionResponse(exceptionFunction), times);

    public ICompletedSetup ThrowsUsing(Func<HttpRequestMessage, Exception> exceptionFunction) => Respond(ExceptionResponse(exceptionFunction), null);

    public ICountedHttpSetup<TFunction, TThrowFunction> ThrowsUsing(Func<HttpRequestMessage, Exception> exceptionFunction, Func<ISetupTimes, Times> times) => Respond(ExceptionResponse(exceptionFunction), times);

    public ICompletedSetup ThrowsUsing(Func<Exception> exceptionFunction) => Respond(ExceptionResponse(exceptionFunction), null);

    public ICountedHttpSetup<TFunction, TThrowFunction> ThrowsUsing(Func<Exception> exceptionFunction, Func<ISetupTimes, Times> times) => Respond(ExceptionResponse(exceptionFunction), times);

    public ICompletedSetup ThenReturns(HttpStatusCode statusCode) => Returns(statusCode);

    public ICountedHttpSetup<TFunction, TThrowFunction> ThenReturns(HttpStatusCode statusCode, Func<ISetupTimes, Times> times) => Returns(statusCode, times);

    public ICompletedSetup ThenReturns<TContent>(HttpStatusCode statusCode, TContent content) => Returns(statusCode, content);

    public ICountedHttpSetup<TFunction, TThrowFunction> ThenReturns<TContent>(HttpStatusCode statusCode, TContent content, Func<ISetupTimes, Times> times) => Returns(statusCode, content, times);

    public ICompletedSetup ThenReturnsUsing(TFunction responseFunction) => ReturnsUsing(responseFunction);

    public ICountedHttpSetup<TFunction, TThrowFunction> ThenReturnsUsing(TFunction responseFunction, Func<ISetupTimes, Times> times) => ReturnsUsing(responseFunction, times);

    public ICompletedSetup ThenReturnsUsing(Func<HttpRequestMessage, HttpResponseMessage> responseFunction) => ReturnsUsing(responseFunction);

    public ICountedHttpSetup<TFunction, TThrowFunction> ThenReturnsUsing(Func<HttpRequestMessage, HttpResponseMessage> responseFunction, Func<ISetupTimes, Times> times) => ReturnsUsing(responseFunction, times);

    public ICompletedSetup ThenThrows(Exception exception) => Throws(exception);

    public ICountedHttpSetup<TFunction, TThrowFunction> ThenThrows(Exception exception, Func<ISetupTimes, Times> times) => Throws(exception, times);

    public ICompletedSetup ThenThrows<TException>()
        where TException : Exception, new()
        => Throws<TException>();

    public ICountedHttpSetup<TFunction, TThrowFunction> ThenThrows<TException>(Func<ISetupTimes, Times> times)
        where TException : Exception, new()
        => Throws<TException>(times);

    public ICompletedSetup ThenThrowsUsing(TThrowFunction exceptionFunction) => ThrowsUsing(exceptionFunction);

    public ICountedHttpSetup<TFunction, TThrowFunction> ThenThrowsUsing(TThrowFunction exceptionFunction, Func<ISetupTimes, Times> times) => ThrowsUsing(exceptionFunction, times);

    public ICompletedSetup ThenThrowsUsing(Func<HttpRequestMessage, Exception> exceptionFunction) => ThrowsUsing(exceptionFunction);

    public ICountedHttpSetup<TFunction, TThrowFunction> ThenThrowsUsing(Func<HttpRequestMessage, Exception> exceptionFunction, Func<ISetupTimes, Times> times) => ThrowsUsing(exceptionFunction, times);

    public ICompletedSetup ThenThrowsUsing(Func<Exception> exceptionFunction) => ThrowsUsing(exceptionFunction);

    public ICountedHttpSetup<TFunction, TThrowFunction> ThenThrowsUsing(Func<Exception> exceptionFunction, Func<ISetupTimes, Times> times) => ThrowsUsing(exceptionFunction, times);

    private static Func<HttpCall, HttpResponseMessage> StatusResponse(HttpStatusCode statusCode)
        => _ => new HttpResponseMessage(statusCode);

    private static Func<HttpCall, HttpResponseMessage> JsonResponse<TContent>(HttpStatusCode statusCode, TContent content)
    {
        var json = JsonSerializer.Serialize(content, HttpJson.Options);
        return _ => new HttpResponseMessage(statusCode)
        {
            Content = new StringContent(json, Encoding.UTF8, MediaTypeNames.Application.Json),
        };
    }

    private static Func<HttpCall, HttpResponseMessage> FunctionResponse(Func<HttpRequestMessage, HttpResponseMessage> responseFunction)
    {
        ArgumentNullException.ThrowIfNull(responseFunction);
        return call => responseFunction(call.Request);
    }

    private static Func<HttpCall, HttpResponseMessage> ExceptionResponse(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        return _ => throw exception;
    }

    private static Func<HttpCall, HttpResponseMessage> ExceptionResponse<TException>()
        where TException : Exception, new()
        => static _ => throw new TException();

    private static Func<HttpCall, HttpResponseMessage> ExceptionResponse(Func<HttpRequestMessage, Exception> exceptionFunction)
    {
        ArgumentNullException.ThrowIfNull(exceptionFunction);
        return call => throw exceptionFunction(call.Request);
    }

    private static Func<HttpCall, HttpResponseMessage> ExceptionResponse(Func<Exception> exceptionFunction)
    {
        ArgumentNullException.ThrowIfNull(exceptionFunction);
        return _ => throw exceptionFunction();
    }

    private Func<HttpCall, HttpResponseMessage> FunctionResponse(TFunction responseFunction)
    {
        ArgumentNullException.ThrowIfNull(responseFunction);
        return call => invokeFunction(responseFunction, call);
    }

    private Func<HttpCall, HttpResponseMessage> ExceptionResponse(TThrowFunction exceptionFunction)
    {
        ArgumentNullException.ThrowIfNull(exceptionFunction);
        return call => throw invokeThrowFunction(exceptionFunction, call);
    }

    private HttpSetup<TFunction, TAction, TThrowFunction> Respond(Func<HttpCall, HttpResponseMessage> response, Func<ISetupTimes, Times>? times)
    {
        AddStep(response, times);
        return this;
    }
}
