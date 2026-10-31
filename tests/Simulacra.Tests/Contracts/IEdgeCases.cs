namespace Simulacra.Tests.Contracts;

public interface IEdgeCases
{
    string Init { get; init; }

    void Keywords(int @class, string @event, object @params);

    void Modifiers(in int input, ref readonly int readOnlyRef, params int[] rest);

    (int Count, string Name) Tuple((string Name, int Count) value);

    dynamic Dynamic(dynamic value, IList<dynamic> list);

    int Optional(string? text, int count = 3, CancellationToken cancellationToken = default);

    string DefaultImplementation() => "default";
}

public interface IDisposableEdgeCases : IEdgeCases, IDisposable
{
}
