using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using Doppelganger.Http;
using Doppelganger.Matching;

namespace Doppelganger;

/// <summary>
/// A mock of <see cref="HttpClient"/>, created with <c>new HttpClientMock()</c>. It only has the members that configure
/// and check the mock; the client to pass to the code under test is <see cref="Instance"/>.
/// </summary>
/// <remarks>
/// <c>Setup</c> and <c>Verify</c> lambdas receive the requests the client can send: <c>r.Get(url)</c>,
/// <c>r.Post(url, body)</c> and the like, and <c>r.Send(request)</c> for anything else. Arguments are plain values or
/// matchers from <see cref="It"/>.
/// </remarks>
public sealed class HttpClientMock
{
    private readonly HttpMockCore _core;

    /// <summary>
    /// Initializes a new instance of the <see cref="HttpClientMock"/> class: a mock of <see cref="HttpClient"/>. Configure
    /// and check it through this <see cref="HttpClientMock"/>, and pass <see cref="Instance"/> to the code under test.
    /// </summary>
    /// <param name="behavior">Whether requests without a setup fail (strict) or get an empty 404 Not Found (loose).</param>
    [SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The handler lives as long as the mock, and holds nothing to dispose")]
    public HttpClientMock(MockBehavior behavior = MockBehavior.Loose)
    {
        _core = new HttpMockCore(behavior);
        Instance = new MockHttpClient(new MockHttpMessageHandler(_core, () => Instance!.BaseAddress));
    }

    /// <summary>
    /// The client to pass to the code under test. Its <see cref="HttpClient.BaseAddress"/> is <c>http://localhost/</c>,
    /// and disposing it does nothing, so it can be handed out more than once, such as by a mocked
    /// <c>IHttpClientFactory</c>.
    /// </summary>
    public HttpClient Instance { get; }

    /// <summary>
    /// Sets up the response to one request, such as
    /// <c>Setup(r => r.Get("users/1").Returns(HttpStatusCode.OK, user))</c>. Every request needs a response:
    /// <c>Returns</c>, <c>ReturnsUsing</c>, <c>Throws</c> or <c>ThrowsUsing</c>. The latest setup that matches a request wins.
    /// </summary>
    public void Setup(Func<IHttpRequests, ICompletedSetup> setup)
    {
        ArgumentNullException.ThrowIfNull(setup);
        _core.AddSetup(Run(setup, nameof(Setup)));
    }

    /// <summary>
    /// Verifies that a request was sent the expected number of times, such as
    /// <c>Verify(r => r.Post("users", It.IsAny&lt;CreateUser&gt;()), Times.Once)</c>.
    /// </summary>
    public void Verify(Func<IHttpRequests, ICall> request, Times times)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(times);
        _core.Verify(Run(request, nameof(Verify)).Matcher, times);
    }

    /// <summary>
    /// Verifies that every request sent was matched by an earlier <c>Verify</c>.
    /// </summary>
    public void VerifyNoOtherCalls() => _core.VerifyNoOtherCalls();

    /// <summary>
    /// Runs a <c>Setup</c> or <c>Verify</c> lambda, which must make exactly one request and return its setup.
    /// </summary>
    private static HttpSetup Run<TResult>(Func<IHttpRequests, TResult> lambda, string method)
    {
        var requests = new HttpRequests();
        MatcherCapture.Clear();
        try
        {
            var result = lambda(requests);
            if (MatcherCapture.Count > 0)
            {
                throw new MockException($"The lambda passed to {method} used It.IsAny or It.Is outside the arguments of the request it makes, such as in Returns. Matchers only work as arguments of the requests.");
            }

            if (requests.Made.Count != 1 || !ReferenceEquals(result, requests.Made[0]))
            {
                throw new MockException($"The lambda passed to {method} made {requests.Made.Count} requests. It must make exactly one, such as r => r.Get(\"users\").");
            }

            return requests.Made[0];
        }
        finally
        {
            MatcherCapture.Clear();
        }
    }

    /// <inheritdoc/>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public override bool Equals(object? obj) => base.Equals(obj);

    /// <inheritdoc/>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public override int GetHashCode() => base.GetHashCode();

    /// <inheritdoc/>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public override string ToString() => "Mock<HttpClient>";
}
