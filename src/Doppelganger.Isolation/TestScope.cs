namespace Doppelganger;

// Where a static mock is active: the test that created it when the test framework identifies tests (see RunningTest),
// else the class or collection an xUnit fixture created it for, and always the async flow that created it. Work that
// doesn't flow the ExecutionContext is never covered.
internal sealed class TestScope
{
    private readonly AsyncLocal<bool> _flow = new();
    private readonly RunningTest _created;

    public TestScope()
    {
        // AsyncLocal set in a synchronous constructor stays visible to the caller and flows into what it awaits
        _flow.Value = true;
        _created = RunningTest.Current;
    }

    public bool IsActive => _flow.Value || RunningTest.IsCurrentIn(_created);

    // Null when the scope follows the async flow alone, or a fixture's class or collection
    public string? TestName => _created.Test is null ? null : _created.Name;
}
