namespace SourceGeneration;

/// <summary>
/// The result of <see cref="Proxyability.Check"/>.
/// </summary>
internal enum ProxyCheck
{
    Supported,
    Unsupported,
    Deferred,
}
