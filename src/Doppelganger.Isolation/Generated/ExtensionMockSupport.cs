using System.ComponentModel;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using Doppelganger.Matching;
using Doppelganger.Setups;
using static Doppelganger.MockCore;

namespace Doppelganger.Generated;

/// <summary>
/// Called by the setup members generated on <see cref="IMockedExtensions{T}"/> for the extension methods that apply to a
/// mocked type, and by the generated registration of the ones that test code names. Not meant to be used directly.
/// </summary>
/// <remarks>
/// Like <see cref="MockSupport"/>, but the member is a static extension method, given as a delegate to it, such as
/// <c>new Func&lt;IEnumerable&lt;int&gt;, bool&gt;(Enumerable.Any)</c>: the mock intercepts it for its instance, and
/// records the call the delegate makes on the instance with placeholder arguments. The arguments handed over are those
/// after the receiver.
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class ExtensionMockSupport
{
    /// <summary>
    /// Called by a generated module initializer with the extension methods that SetupExtension and VerifyExtension
    /// lambdas in the assembly name for mocks of <paramref name="receiver"/>. A mock records calls to them from its
    /// creation, so <c>VerifyExtension</c> sees calls made before any setup.
    /// </summary>
    public static void Register(Type receiver, params Delegate[] extensions)
    {
        ArgumentNullException.ThrowIfNull(receiver);
        ArgumentNullException.ThrowIfNull(extensions);
        ExtensionMocks.Register(receiver, extensions.Select(static e => e.Method));
    }

    public static ISetup<TResult, TFunction, TAction, TThrowFunction> Method<TMock, TResult, TFunction, TAction, TThrowFunction>(IMockedExtensions<TMock> extensions, Delegate extension, ResultKind kind, string member, params Slot[] arguments)
        where TMock : class
        where TFunction : Delegate
        where TAction : Delegate
        where TThrowFunction : Delegate
    {
        var (state, call) = Prepare(extensions, extension);
        ArgumentNullException.ThrowIfNull(arguments);
        var matchers = ArgumentPairing.Pair(member, arguments);
        return state.Add(new ValueSetup<TResult, TFunction, TAction, TThrowFunction>(() => state.Core.Record(call, CallKind.Call, matchers), null, kind));
    }

    public static IVoidSetup<TAction, TThrowFunction> VoidMethod<TMock, TAction, TThrowFunction>(IMockedExtensions<TMock> extensions, Delegate extension, ResultKind kind, string member, params Slot[] arguments)
        where TMock : class
        where TAction : Delegate
        where TThrowFunction : Delegate
    {
        var (state, call) = Prepare(extensions, extension);
        ArgumentNullException.ThrowIfNull(arguments);
        var matchers = ArgumentPairing.Pair(member, arguments);
        return state.Add(new VoidSetup<TAction, TThrowFunction>(() => state.Core.Record(call, CallKind.Call, matchers), null, kind));
    }

    /// <summary>
    /// The getter of a C# 14 extension property, given as a delegate to its implementation method, <c>get_Name</c>.
    /// </summary>
    public static ISetup<TValue, Func<TValue>, Action, Func<Exception>> PropertyGetter<TMock, TValue>(IMockedExtensions<TMock> extensions, Delegate getter)
        where TMock : class
    {
        var (state, call) = Prepare(extensions, getter);
        return state.Add(new ValueSetup<TValue, Func<TValue>, Action, Func<Exception>>(() => state.Core.Record(call, CallKind.Call, []), null, ResultKind.Value));
    }

    // The extension is intercepted for the mock's instance before anything records a call to it, which would otherwise
    // run its real code. The call passes the instance and a default value for every other parameter
    private static (MockedMembers State, Action Call) Prepare<TMock>(IMockedExtensions<TMock> extensions, Delegate extension)
        where TMock : class
    {
        ArgumentNullException.ThrowIfNull(extensions);
        ArgumentNullException.ThrowIfNull(extension);
        var state = extensions as MockedMembers ?? throw new ArgumentException("Not the state of a mock's SetupExtension or VerifyExtension lambda.", nameof(extensions));
        var method = extension.Method;
        ExtensionMocks.Intercept(state.Core, state.Instance, [method]);

        object?[] arguments = [state.Instance, .. method.GetParameters().Skip(1).Select(static p => Default(p.ParameterType))];
        return (state, () =>
        {
            try
            {
                method.Invoke(null, (object?[])arguments.Clone());
            }
            catch (TargetInvocationException exception) when (exception.InnerException is not null)
            {
                ExceptionDispatchInfo.Throw(exception.InnerException);
            }
        });
    }

    private static object? Default(Type type)
        => type.IsValueType && Nullable.GetUnderlyingType(type) is null ? RuntimeHelpers.GetUninitializedObject(type) : null;
}
