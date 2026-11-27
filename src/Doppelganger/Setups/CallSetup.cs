using System.Reflection;
using System.Runtime.ExceptionServices;
using Doppelganger.Generated;
using Doppelganger.Matching;
using Simulacra;

namespace Doppelganger.Setups;

/// <summary>
/// One call made in a <c>Setup</c> or <c>Verify</c> lambda. The call is recorded against the mock only once the
/// lambda has returned, so a setup is complete before it is registered.
/// </summary>
internal abstract class CallSetup(Func<CallMatcher> record, object? root, ResultKind kind) : ICall
{
    private CallMatcher? _matcher;
    private Response? _response;

    /// <summary>
    /// The member handle this setup came from: itself, or the property or indexer it sets.
    /// </summary>
    public object Root => root ?? this;

    public CallMatcher Matcher => _matcher ??= record();

    protected ResultKind Kind { get; } = kind;

    /// <summary>
    /// The response without <c>Returns</c>, <c>Callback</c> or <c>Throws</c>, or null when the setup needs one.
    /// </summary>
    protected abstract Response? DefaultResponse { get; }

    public Setup CreateSetup()
        => new(Matcher, _response ?? DefaultResponse ?? throw new MockException($"The setup of {Matcher} has no Returns or Throws."), CanRespondTo);

    /// <summary>
    /// Whether the response fits a call of <paramref name="method"/>, which matched the setup's method or derives its
    /// generic type arguments from it.
    /// </summary>
    protected virtual bool CanRespondTo(MethodInfo method) => true;

    protected void SetResponse(Response response)
    {
        if (_response is not null)
        {
            throw new MockException("A setup has one response.");
        }

        _response = response;
    }

    /// <summary>
    /// Runs a delegate the setup was given with the call's arguments: those after the receiver, for an extension method
    /// called on the mock, as the delegate has the setup member's parameters.
    /// </summary>
    protected object? Invoke(Delegate function, object?[] arguments)
    {
        try
        {
            return function.DynamicInvoke(Matcher.HasReceiver ? arguments[1..] : arguments);
        }
        catch (TargetInvocationException exception) when (exception.InnerException is not null)
        {
            ExceptionDispatchInfo.Throw(exception.InnerException);
            throw;
        }
    }
}
