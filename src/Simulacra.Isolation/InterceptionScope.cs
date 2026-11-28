using System.Diagnostics;

namespace Simulacra.Isolation;

// The test that created it, when Microsoft.Testing.Platform identifies tests (MSTest 4.5+ with its diagnostics on),
// otherwise the async flow that created it. Work that doesn't flow the ExecutionContext is never covered.
internal sealed class InterceptionScope
{
    private readonly AsyncLocal<bool> _flow = new();
    private readonly Activity? _test;

    public InterceptionScope()
    {
        // AsyncLocal set in a synchronous constructor stays visible to the caller and flows into what it awaits
        _flow.Value = true;
        _test = TestSpan.Current;
    }

    public bool IsActive => _flow.Value || (_test is not null && ReferenceEquals(TestSpan.Current, _test));

    // Null when the scope follows the async flow alone
    public string? TestName => _test?.GetTagItem(TestSpan.TestNameTag) as string;
}
