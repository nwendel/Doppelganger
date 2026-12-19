using System.Reflection;
using System.Runtime.ExceptionServices;
using Doppelganger.Generated;
using Doppelganger.Matching;
using Simulacra;

namespace Doppelganger.Setups;

// Recorded only once the lambda returns, so the setup is complete when it's registered
internal abstract class CallSetup(Func<CallMatcher> record, object? root, ResultKind kind) : ICall
{
    private readonly List<Step> _steps = [];
    private CallMatcher? _matcher;

    // Itself, or the property or indexer it sets
    public object Root => root ?? this;

    public CallMatcher Matcher => _matcher ??= record();

    protected ResultKind Kind { get; } = kind;

    // Null when the setup needs Returns, Callback or Throws
    protected abstract Response? DefaultResponse { get; }

    public Setup CreateSetup()
    {
        IReadOnlyList<Step> steps = _steps.Count > 0
            ? [.. _steps]
            : [new Step(DefaultResponse ?? throw new MockException($"The setup of {Matcher} has no Returns or Throws."), null)];
        return new(Matcher, steps, CanRespondTo);
    }

    protected virtual bool CanRespondTo(MethodInfo method) => true;

    protected void AddStep(Response response, Func<ISetupTimes, Times>? times = null)
    {
        if (_steps.Count > 0 && _steps[^1].Count is null)
        {
            throw new MockException("A response without a count answers every call, so nothing can follow it.");
        }

        _steps.Add(new Step(response, times is null ? null : Times.Count(times)));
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
