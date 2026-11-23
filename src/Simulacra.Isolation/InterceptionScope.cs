using System.Diagnostics;

namespace Simulacra.Isolation;

/// <summary>
/// Which calls an interception applies to: the calls made in the test that created the scope, when the test platform
/// identifies the test, and otherwise the calls made in the async flow that created it.
/// </summary>
/// <remarks>
/// <para>
/// Microsoft.Testing.Platform identifies the running test for frameworks that use its <c>TestExecution</c> API (MSTest
/// 4.5 and later), once its diagnostics are on: add the Microsoft.Testing.Extensions.OpenTelemetry package and register
/// it with <c>AddTestingPlatformDiagnostics</c>. A scope created in such a test is active anywhere in it, including
/// after an <see langword="async"/> initialize method that created it has returned.
/// </para>
/// <para>
/// Otherwise, and in addition, the scope is active in the async flow that created it: in the code that created it, and
/// in what that code calls, awaits and starts afterwards, but not in other tests running in parallel. An
/// <see langword="async"/> method's changes to the flow end when it returns, so a scope created in one is only active
/// until then.
/// </para>
/// <para>
/// Neither reaches work that doesn't flow the <see cref="ExecutionContext"/>, such as
/// <see cref="ThreadPool.UnsafeQueueUserWorkItem(WaitCallback, object?)"/>.
/// </para>
/// </remarks>
public sealed class InterceptionScope
{
    private readonly AsyncLocal<bool> _flow = new();
    private readonly Activity? _test;

    /// <summary>
    /// Initializes a new instance of the <see cref="InterceptionScope"/> class, for the current test, or the current
    /// async flow.
    /// </summary>
    public InterceptionScope()
    {
        // AsyncLocal changes made in a synchronous constructor stay visible to its caller, and flow into what it awaits
        _flow.Value = true;
        _test = TestSpan.Current;
    }

    /// <summary>
    /// Gets a value indicating whether the scope is active for the calling code: it runs in the test, or the async flow,
    /// that created the scope.
    /// </summary>
    public bool IsActive => _flow.Value || (_test is not null && ReferenceEquals(TestSpan.Current, _test));

    /// <summary>
    /// Gets the name of the test the scope belongs to, or <see langword="null"/> when the test platform didn't identify
    /// one and the scope follows the async flow alone.
    /// </summary>
    public string? TestName => _test?.GetTagItem(TestSpan.TestNameTag) as string;
}
