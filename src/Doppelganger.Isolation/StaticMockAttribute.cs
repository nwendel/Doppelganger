namespace Doppelganger;

/// <summary>
/// Generates a mock class for the static class <see cref="Type"/>, such as <c>[assembly: StaticMock(typeof(File))]</c>
/// for a <c>FileMock</c>, whose <c>Setup</c> and <c>Verify</c> lambdas get the class's statics with their own
/// signatures: <c>file.Setup(s =&gt; s.ReadAllText(Any&lt;string&gt;()).Returns("text"))</c>. Static classes can't be
/// type arguments, so they can't use <see cref="StaticMock{T}"/>; every other type does.
/// </summary>
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
public sealed class StaticMockAttribute(Type type) : Attribute
{
    /// <summary>
    /// The static class to mock.
    /// </summary>
    public Type Type { get; } = type;

    /// <summary>
    /// The name of the generated mock class, in the <c>Doppelganger</c> namespace. By default the class's name followed
    /// by <c>Mock</c>, such as <c>FileMock</c>; set it when two static classes have the same name.
    /// </summary>
    public string? Name { get; set; }
}
