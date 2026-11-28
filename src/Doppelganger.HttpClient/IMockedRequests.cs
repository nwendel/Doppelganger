using System.Diagnostics.CodeAnalysis;

namespace Doppelganger;

/// <summary>
/// The requests <see cref="HttpClientMock.Setup"/> and <see cref="HttpClientMock.Verify"/> lambdas can make.
/// Arguments are plain values or matchers from <see cref="Arguments"/>.
/// </summary>
/// <remarks>
/// URLs are absolute or relative to the base address, and compared with the whole URL including the query string.
/// Bodies are compared as JSON (web defaults); a body matcher gets the body deserialized to its type. See
/// docs/httpclient.md.
/// </remarks>
[SuppressMessage("Design", "CA1054:URI-like parameters should not be strings", Justification = "URLs are strings so relative URLs and string matchers read naturally; there is one way to write one")]
public interface IMockedRequests : IFluentInterface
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
    /// <c>Any&lt;T&gt;()</c> for any body of that type.
    /// </summary>
    IHttpSetup<Func<string, T, HttpResponseMessage>, Action<string, T>, Func<string, T, Exception>> Post<T>(string url, T body);

    /// <summary>
    /// A <c>PUT</c> request to <paramref name="url"/> with a JSON <paramref name="body"/>. Use
    /// <c>Any&lt;T&gt;()</c> for any body of that type.
    /// </summary>
    IHttpSetup<Func<string, T, HttpResponseMessage>, Action<string, T>, Func<string, T, Exception>> Put<T>(string url, T body);

    /// <summary>
    /// A <c>PATCH</c> request to <paramref name="url"/> with a JSON <paramref name="body"/>. Use
    /// <c>Any&lt;T&gt;()</c> for any body of that type.
    /// </summary>
    IHttpSetup<Func<string, T, HttpResponseMessage>, Action<string, T>, Func<string, T, Exception>> Patch<T>(string url, T body);

    /// <summary>
    /// Any request, for what the other members don't cover, such as headers, other methods or bodies that are not JSON.
    /// It takes a matcher: <c>Send(Any&lt;HttpRequestMessage&gt;(m => m.Headers.Authorization == null))</c>. The
    /// request's content is buffered, so it can be read in the matcher and in the delegates.
    /// </summary>
    IHttpSetup<Func<HttpRequestMessage, HttpResponseMessage>, Action<HttpRequestMessage>, Func<HttpRequestMessage, Exception>> Send(HttpRequestMessage request);
}
