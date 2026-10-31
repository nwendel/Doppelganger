namespace Doppelganger.Http;

/// <summary>
/// The handler behind the mock's client, which hands every request to the mock.
/// </summary>
internal sealed class MockHttpMessageHandler(HttpMockCore core, Func<Uri?> baseAddress) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        => core.SendAsync(request, baseAddress(), cancellationToken);
}
