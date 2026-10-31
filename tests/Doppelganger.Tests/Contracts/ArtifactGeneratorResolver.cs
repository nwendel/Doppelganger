namespace Doppelganger.Tests.Contracts;

public enum ArtifactType
{
    Pdf,
    Word,
}

public interface IArtifactGenerator
{
    string Generate();
}

public delegate IArtifactGenerator? ArtifactGeneratorResolver(ArtifactType type);

public delegate T Factory<T>(string name);

public delegate bool TryResolve(string key, out int value, ref int attempts);