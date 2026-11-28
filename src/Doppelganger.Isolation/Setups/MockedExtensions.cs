namespace Doppelganger.Setups;

internal sealed class MockedExtensions<T>(MockCore core, T instance) : MockedMembers(core, instance), IMockedExtensions<T>
    where T : class
{
    public override string Example => "e => e.Any().Returns(true)";
}
