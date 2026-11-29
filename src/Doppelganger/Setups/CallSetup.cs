using System.Reflection;
using System.Runtime.ExceptionServices;
using Doppelganger.Generated;
using Doppelganger.Matching;
using Simulacra;

namespace Doppelganger.Setups;

// Recorded only once the lambda returns, so the setup is complete when it's registered
internal abstract class CallSetup(Func<CallMatcher> record, object? root, ResultKind kind) : ICall
{
    private CallMatcher? _matcher;
    private Response? _response;

    // Itself, or the property or indexer it sets
    public object Root => root ?? this;

    public CallMatcher Matcher => _matcher ??= record();

    protected ResultKind Kind { get; } = kind;

    // Null when the setup needs Returns, Callback or Throws
    protected abstract Response? DefaultResponse { get; }

    public Setup CreateSetup()
        => new(Matcher, _response ?? DefaultResponse ?? throw new MockException($"The setup of {Matcher} has no Returns or Throws."), CanRespondTo);

    protected virtual bool CanRespondTo(MethodInfo method) => true;

    protected void SetResponse(Response response)
    {
        if (_response is not null)
        {
            throw new MockException("A setup has one response.");
        }

        _response = response;
    }

    // Extension calls on the mock leave out the receiver, as the delegate has the setup member's parameters. What the
    // delegate assigns to its out and ref parameters is kept in arguments.
    protected object? Invoke(Delegate function, object?[] arguments)
    {
        var passed = Matcher.HasReceiver ? arguments[1..] : arguments;
        try
        {
            return function.DynamicInvoke(passed);
        }
        catch (TargetInvocationException exception) when (exception.InnerException is not null)
        {
            ExceptionDispatchInfo.Throw(exception.InnerException);
            throw;
        }
        finally
        {
            if (Matcher.HasReceiver)
            {
                passed.CopyTo(arguments, 1);
            }
        }
    }
}
