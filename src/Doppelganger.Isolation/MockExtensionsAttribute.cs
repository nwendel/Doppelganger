namespace Doppelganger;

/// <summary>
/// Lets <see cref="Mock{T}"/> set up and verify the extension methods of <see cref="ExtensionClass"/>, such as
/// <c>[assembly: MockExtensions(typeof(Enumerable))]</c>, for every mocked type they apply to:
/// <c>numbers.Setup(b =&gt; b.Any().Returns(true))</c>. The package's profiler intercepts an extension method for the
/// mock's instance only; called on anything else, it runs its real code. Classic <c>this</c> extension methods and the
/// methods and properties of C# 14 extension blocks are included, generic ones when the receiver gives all their type
/// arguments, as <c>Any&lt;TSource&gt;</c> does.
/// </summary>
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
public sealed class MockExtensionsAttribute(Type extensionClass) : Attribute
{
    /// <summary>
    /// The static class whose extension methods mocks get.
    /// </summary>
    public Type ExtensionClass { get; } = extensionClass;
}
