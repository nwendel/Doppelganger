using System.Diagnostics.CodeAnalysis;

namespace Doppelganger;

/// <summary>
/// The requests an <see cref="HttpClient"/> can send, as the lambdas passed to <see cref="HttpClientMock.Setup"/> and
/// <see cref="HttpClientMock.Verify"/> see them. Arguments are plain values or matchers from <see cref="It"/>.
/// </summary>
/// <remarks>
/// <para>
/// A URL is absolute, or relative to <see cref="HttpClientMock.Instance"/>'s base address, and is compared with the
/// request's whole URL, query string included. A URL matcher, such as <c>It.Is&lt;string&gt;(u => u.StartsWith(...))</c>,
/// gets the request's absolute URL.
/// </para>
/// <para>
/// A plain body is compared with the request's body as JSON. A body matcher gets the request's body deserialized to the
/// matcher's type, and does not match a body that can't be. JSON uses the web defaults, as <c>ReadFromJsonAsync</c> does.
/// </para>
/// <para>
/// <c>ReturnsUsing</c>, <c>Callback</c> and <c>ThrowsUsing</c> take a delegate with the request member's parameters
/// (the absolute URL and the deserialized body, or the <see cref="HttpRequestMessage"/> for <see cref="Send"/>), or a
/// delegate that takes the <see cref="HttpRequestMessage"/>.
/// </para>
/// </remarks>
[SuppressMessage("Design", "CA1054:URI-like parameters should not be strings", Justification = "URLs are strings so relative URLs and string matchers read naturally; there is one way to write one")]
public interface IHttpRequests : IFluentInterface
{
    /// <summary>
    /// A <c>GET</c> request to <paramref name="url"/>.
    /// </summary>
    IHttpSetup<Func<string, HttpResponseMessage>, Action<string>, Func<string, Exception>> Get(string url);

    /// <summary>
    /// A <c>DELETE</c> request to <paramref name="url"/>.
    /// </summary>
    IHttpSetup<Func<string, HttpResponseMessage>, Action<string>, Func<string, Exception>> Delete(string url);

    /// <summary>
    /// A <c>POST</c> request to <paramref name="url"/> with a JSON <paramref name="body"/>. Use
    /// <c>It.IsAny&lt;T&gt;()</c> for any body of that type.
    /// </summary>
    IHttpSetup<Func<string, T, HttpResponseMessage>, Action<string, T>, Func<string, T, Exception>> Post<T>(string url, T body);

    /// <summary>
    /// A <c>PUT</c> request to <paramref name="url"/> with a JSON <paramref name="body"/>. Use
    /// <c>It.IsAny&lt;T&gt;()</c> for any body of that type.
    /// </summary>
    IHttpSetup<Func<string, T, HttpResponseMessage>, Action<string, T>, Func<string, T, Exception>> Put<T>(string url, T body);

    /// <summary>
    /// A <c>PATCH</c> request to <paramref name="url"/> with a JSON <paramref name="body"/>. Use
    /// <c>It.IsAny&lt;T&gt;()</c> for any body of that type.
    /// </summary>
    IHttpSetup<Func<string, T, HttpResponseMessage>, Action<string, T>, Func<string, T, Exception>> Patch<T>(string url, T body);

    /// <summary>
    /// Any request, for what the other members don't cover, such as headers, other methods or bodies that are not JSON.
    /// It takes a matcher: <c>Send(It.Is&lt;HttpRequestMessage&gt;(m => m.Headers.Authorization == null))</c>. The
    /// request's content is buffered, so it can be read in the matcher and in the delegates.
    /// </summary>
    IHttpSetup<Func<HttpRequestMessage, HttpResponseMessage>, Action<HttpRequestMessage>, Func<HttpRequestMessage, Exception>> Send(HttpRequestMessage request);
}
