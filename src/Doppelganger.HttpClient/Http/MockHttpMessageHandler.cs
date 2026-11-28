namespace Doppelganger.Http;

internal sealed class MockHttpMessageHandler(HttpMockCore core, Func<Uri?> baseAddress) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        => core.SendAsync(request, baseAddress(), cancellationToken);
}
