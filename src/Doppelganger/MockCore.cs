using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text;
using Doppelganger.Matching;
using Doppelganger.Setups;
using Simulacra;
using Simulacra.Behaviors;

namespace Doppelganger;

// The only behavior in the pipeline. Order: recorded calls, setups, event subscriptions, then the loose/strict
// fallback.
internal sealed class MockCore(MockBehavior behavior) : ISimulacrumBehavior
{
    private static readonly DefaultValueBehavior _defaultValues = new();

    // Set while a lambda like x => x.Name = "a" runs, to see which call it makes
    [ThreadStatic]
    private static MockCore? _recordingCore;

    [ThreadStatic]
    private static List<IMethodInvocation>? _recorded;

    private readonly Lock _lock = new();
    private readonly List<Setup> _setups = [];
    private readonly List<Call> _calls = [];
    private readonly Dictionary<PropertyInfo, object?> _propertyValues = [];
    private readonly Dictionary<EventInfo, Delegate?> _handlers = [];

    // Calls the test project made itself, which run the real code: by the method intercepted, a generic one as its
    // definition
    private readonly Dictionary<MethodInfo, int> _testCalls = [];

    // Set by Doppelganger.Isolation, to intercept the extension methods the test's lambdas name
    public static Action<MockCore, object, Type>? Created { get; set; }

    // Set by Doppelganger.Isolation, to turn its profiler's failures into a MockException
    public static Func<Type, Func<object>, object>? Creating { get; set; }

    public MockBehavior Behavior { get; } = behavior;

    public bool IsRecording => _recordingCore == this;

    public static bool IsRecordingAny => _recordingCore is not null;

    public bool AppliesTo(IMethodInvocation invocation) => true;

    public bool HasSetupFor(MethodInfo method)
    {
        lock (_lock)
        {
            return _setups.Exists(s => Accessors.IsSameOrDerivedMethod(s.Matcher.Method, method));
        }
    }

    public bool HasMatchingSetup(IMethodInvocation invocation)
    {
        lock (_lock)
        {
            return _setups.Exists(s => s.Applies(invocation));
        }
    }

    // For a call the test project made itself, so a failing Verify can tell why it wasn't counted
    public void AddTestCall(MethodInfo method)
    {
        lock (_lock)
        {
            _testCalls[method] = _testCalls.GetValueOrDefault(method) + 1;
        }
    }

    // For calls another mock answers, which Verify still counts
    public void AddCall(IMethodInvocation invocation)
    {
        lock (_lock)
        {
            _calls.Add(new Call(invocation, isEventAccessor: false));
        }
    }

    public IMethodReturn Execute(IMethodInvocation invocation, ExecuteNext next)
    {
        if (_recordingCore == this)
        {
            // Leave out/ref arguments unchanged, so recording doesn't reset the variables a setup reads
            _recorded!.Add(invocation);
            return invocation.CreateValueReturn(_defaultValues.Execute(invocation, next).ReturnValue);
        }

        var @event = Accessors.FindEvent(invocation.Method);
        Setup[] setups;
        lock (_lock)
        {
            _calls.Add(new Call(invocation, @event is not null));
            setups = [.. _setups];
        }

        for (var i = setups.Length - 1; i >= 0; i--)
        {
            if (setups[i].Applies(invocation))
            {
                return setups[i].Respond(invocation);
            }
        }

        if (@event is not null)
        {
            return Subscribe(invocation, @event);
        }

        if (Behavior == MockBehavior.Strict)
        {
            return invocation.CreateExceptionReturn(new MockException($"{CallMatcher.Describe(invocation)} was called on a strict mock, but has no setup."));
        }

        if (Accessors.FindProperty(invocation.Method) is { } property && property.GetIndexParameters().Length == 0)
        {
            return AutoProperty(invocation, property, next);
        }

        return _defaultValues.Execute(invocation, next);
    }

    public void AddSetup(Setup setup)
    {
        lock (_lock)
        {
            _setups.Add(setup);
        }
    }

    // Without matchers, arguments match by equality
    public CallMatcher Record(Action action, CallKind kind, IReadOnlyList<IArgumentMatcher>? matchers)
        => CreateMatcher(RecordInvocation(action, kind), matchers);

    public IMethodInvocation RecordInvocation(Action action, CallKind kind)
    {
        var (previousCore, previousRecorded) = (_recordingCore, _recorded);
        (_recordingCore, _recorded) = (this, []);
        List<IMethodInvocation> recorded;
        try
        {
            action();
            recorded = _recorded;
        }
        finally
        {
            (_recordingCore, _recorded) = (previousCore, previousRecorded);
        }

        if (recorded.Count != 1)
        {
            throw new MockException($"The lambda made {recorded.Count} calls on the mock. It must make exactly one.");
        }

        var invocation = recorded[0];
        CheckKind(invocation, kind);
        return invocation;
    }

    // Without matchers, arguments match by equality. Extension calls get matchers for the parameters after the
    // receiver.
    public static CallMatcher CreateMatcher(IMethodInvocation invocation, IReadOnlyList<IArgumentMatcher>? matchers)
    {
        var parameters = invocation.Method.GetParameters();
        var extension = ExtensionTarget.IsExtensionCall(invocation);
        if (extension && matchers is not null && matchers.Count == parameters.Length - 1)
        {
            matchers = [new AnyMatcher(parameters[0].ParameterType), .. matchers];
        }

        var arguments = new IArgumentMatcher[parameters.Length];
        for (var i = 0; i < parameters.Length; i++)
        {
            var matcher = matchers?[i] ?? new ValueMatcher(invocation.Arguments[i]);

            // out arguments match anything; a plain value is what the setup assigns
            arguments[i] = !parameters[i].IsOut
                ? matcher
                : matcher switch
                {
                    ValueMatcher value => new OutputMatcher(value.Value),
                    OutputMatcher or AnyMatcher => matcher,
                    _ => throw new MockException($"The out parameter {parameters[i].Name} of {CallMatcher.Describe(invocation)} takes a value to assign or Any, not a predicate."),
                };
        }

        return new CallMatcher(invocation.Method, arguments) { HasReceiver = extension };
    }

    private static void CheckKind(IMethodInvocation invocation, CallKind kind)
    {
        var call = CallMatcher.Describe(invocation);
        var property = Accessors.FindProperty(invocation.Method);
        var @event = Accessors.FindEvent(invocation.Method);
        var isSetter = property is not null && Accessors.IsSameMethod(property.SetMethod, invocation.Method);
        var isSubscription = @event is not null && Accessors.IsSameMethod(@event.AddMethod, invocation.Method);

        var error = kind switch
        {
            CallKind.Call when isSetter => $"{call} is a setter.",
            CallKind.Call when @event is not null => $"{call} is an event subscription. Use Raise to raise events.",
            CallKind.Setter when !isSetter => $"{call} is not a setter.",
            CallKind.Subscription when !isSubscription => $"{call} is not an event subscription. Raise takes a lambda such as x => x.Changed += null.",
            _ => null,
        };

        if (error is not null)
        {
            throw new MockException(error);
        }
    }

    public void Verify(CallMatcher matcher, Times times)
    {
        ArgumentNullException.ThrowIfNull(times);

        int count;
        lock (_lock)
        {
            var matching = _calls.Where(c => matcher.Matches(c.Invocation)).ToArray();
            foreach (var call in matching)
            {
                call.Verified = true;
            }

            count = matching.Length;
        }

        if (!times.Matches(count))
        {
            throw new MockException($"Expected {matcher} to be called {times}, but it was called {Times.Format(count)}.{DescribeTestCalls(matcher.Method)}{DescribeCalls()}");
        }
    }

    public void VerifyNoOtherCalls()
    {
        Call[] unverified;
        lock (_lock)
        {
            unverified = _calls.Where(static c => !c.Verified && !c.IsEventAccessor).ToArray();
        }

        if (unverified.Length > 0)
        {
            var calls = string.Join(Environment.NewLine, unverified.Select(static c => "    " + CallMatcher.Describe(c.Invocation)));
            throw new MockException($"Expected no other calls, but these were not verified:{Environment.NewLine}{calls}");
        }
    }

    public void Raise(object sender, CallMatcher subscription, object?[] arguments)
    {
        var @event = Accessors.FindEvent(subscription.Method)!;

        // The sender is always the mock, so it's never passed
        var parameters = @event.EventHandlerType!.GetMethod("Invoke")!.GetParameters();
        var hasSender = parameters.Length > 0 && parameters[0].ParameterType == typeof(object);
        var expected = hasSender ? parameters.Length - 1 : parameters.Length;
        if (arguments.Length != expected)
        {
            throw new MockException($"{@event.Name} is raised with {expected} arguments but {arguments.Length} were given.{(hasSender ? " The sender is always the mock and is not passed." : string.Empty)}");
        }

        Delegate? handler;
        lock (_lock)
        {
            _handlers.TryGetValue(@event, out handler);
        }

        try
        {
            handler?.DynamicInvoke(hasSender ? [sender, .. arguments] : arguments);
        }
        catch (TargetInvocationException exception) when (exception.InnerException is not null)
        {
            ExceptionDispatchInfo.Throw(exception.InnerException);
        }
    }

    private IMethodReturn Subscribe(IMethodInvocation invocation, EventInfo @event)
    {
        var handler = (Delegate?)invocation.Arguments[0];
        lock (_lock)
        {
            _handlers.TryGetValue(@event, out var current);
            _handlers[@event] = Accessors.IsSameMethod(@event.AddMethod, invocation.Method)
                ? Delegate.Combine(current, handler)
                : Delegate.Remove(current, handler);
        }

        return invocation.CreateValueReturn(null);
    }

    private IMethodReturn AutoProperty(IMethodInvocation invocation, PropertyInfo property, ExecuteNext next)
    {
        lock (_lock)
        {
            if (Accessors.IsSameMethod(property.SetMethod, invocation.Method))
            {
                _propertyValues[property] = invocation.Arguments[0];
                return invocation.CreateValueReturn(null);
            }

            if (_propertyValues.TryGetValue(property, out var value))
            {
                return invocation.CreateValueReturn(value);
            }
        }

        return _defaultValues.Execute(invocation, next);
    }

    private string DescribeTestCalls(MethodInfo method)
    {
        int count;
        lock (_lock)
        {
            count = _testCalls.Where(c => c.Key.MetadataToken == method.MetadataToken && c.Key.Module == method.Module).Sum(static c => c.Value);
        }

        return count == 0
            ? string.Empty
            : $" {Formatting.Member(method)} was called {Times.Format(count)} from the test itself, which isn't intercepted: only calls from the code under test, in the projects the test project references, are.";
    }

    private string DescribeCalls()
    {
        string[] calls;
        lock (_lock)
        {
            calls = _calls.Where(static c => !c.IsEventAccessor).Select(static c => CallMatcher.Describe(c.Invocation)).ToArray();
        }

        if (calls.Length == 0)
        {
            return $"{Environment.NewLine}No calls were made on the mock.";
        }

        var builder = new StringBuilder().AppendLine().Append("Calls made on the mock:");
        foreach (var call in calls)
        {
            builder.AppendLine().Append("    ").Append(call);
        }

        return builder.ToString();
    }

    internal enum CallKind
    {
        Call,
        Setter,
        Subscription,
    }

    private sealed class Call(IMethodInvocation invocation, bool isEventAccessor)
    {
        public IMethodInvocation Invocation { get; } = invocation;

        public bool IsEventAccessor { get; } = isEventAccessor;

        public bool Verified { get; set; }
    }
}
