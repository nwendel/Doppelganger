namespace Doppelganger.Setups;

/// <summary>
/// What a <c>SetupExtension</c> or <c>VerifyExtension</c> lambda receives. Generated members intercept the extension
/// method they name for the mock's instance, then register the one call the lambda makes.
/// </summary>
internal sealed class MockedExtensions<T>(MockCore core, T instance) : MockedMembers(core, instance), IMockedExtensions<T>
    where T : class
{
    public override string Example => "e => e.Any().Returns(true)";
}
