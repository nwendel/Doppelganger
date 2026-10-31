using System.Text.Json;

namespace Doppelganger.Http;

/// <summary>
/// A request sent through the mock's client, with its content read, and the client's base address when it was sent.
/// </summary>
internal sealed class HttpCall(HttpRequestMessage request, Uri? baseAddress, string? body)
{
    public HttpRequestMessage Request { get; } = request;

    public Uri? BaseAddress { get; } = baseAddress;

    public HttpMethod Method => Request.Method;

    public string Url { get; } = request.RequestUri?.AbsoluteUri ?? string.Empty;

    /// <summary>
    /// The request's content as text, or null when it has none.
    /// </summary>
    public string? Body { get; } = string.IsNullOrEmpty(body) ? null : body;

    /// <summary>
    /// The body deserialized to <typeparamref name="T"/>, for a request a body matcher has already matched.
    /// </summary>
    public T ReadBody<T>() => Body is null ? default! : JsonSerializer.Deserialize<T>(Body, HttpJson.Options)!;

    public override string ToString() => Body is null ? $"{Method} {Url}" : $"{Method} {Url} {Body}";
}
