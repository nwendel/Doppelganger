namespace Doppelganger.Generators;

// Signature has {0} for the interceptor's name
internal sealed record InterceptorModel(string Attribute, string Signature, string Call, string Positions);
