using System.Diagnostics;

namespace Simulacra.Isolation;

/// <summary>
/// Which calls an interception applies to: those made in the test that created the scope, when the test platform
/// identifies tests, otherwise those made in the async flow that created it.
/// </summary>
/// <remarks>
/// Microsoft.Testing.Platform identifies tests for MSTest 4.5+ with its diagnostics on
/// (Microsoft.Testing.Extensions.OpenTelemetry). Otherwise the scope follows the async flow, so one created in an async
/// method ends when it returns. Work that doesn't flow the <see cref="ExecutionContext"/> is never covered.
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
        // AsyncLocal set in a synchronous constructor stays visible to the caller and flows into what it awaits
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
