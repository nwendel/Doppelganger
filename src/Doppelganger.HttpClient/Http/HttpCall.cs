using System.Text.Json;

namespace Doppelganger.Http;

internal sealed class HttpCall(HttpRequestMessage request, Uri? baseAddress, string? body)
{
    public HttpRequestMessage Request { get; } = request;

    public Uri? BaseAddress { get; } = baseAddress;

    public HttpMethod Method => Request.Method;

    public string Url { get; } = request.RequestUri?.AbsoluteUri ?? string.Empty;

    public string? Body { get; } = string.IsNullOrEmpty(body) ? null : body;

    // Only called after a body matcher has matched
    public T ReadBody<T>() => Body is null ? default! : JsonSerializer.Deserialize<T>(Body, HttpJson.Options)!;

    public override string ToString() => Body is null ? $"{Method} {Url}" : $"{Method} {Url} {Body}";
}
