namespace Doppelganger.Generators;

/// <summary>
/// One intercepted call: the attribute that locates it, the interceptor's signature with <c>{0}</c> for its name, the
/// call it forwards to, and the matcher positions it reports.
/// </summary>
internal sealed record InterceptorModel(string Attribute, string Signature, string Call, string Positions);
