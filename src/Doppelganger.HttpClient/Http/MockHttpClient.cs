using System.Diagnostics.CodeAnalysis;

namespace Doppelganger.Http;

// Dispose does nothing, so code that disposes its clients can be handed the same one again
internal sealed class MockHttpClient : HttpClient
{
    public MockHttpClient(HttpMessageHandler handler)
        : base(handler, disposeHandler: false)
        => BaseAddress = new Uri("http://localhost/");

    [SuppressMessage("Usage", "CA2215:Dispose methods should call base class dispose", Justification = "The mock's client outlives every dispose by the code under test")]
    protected override void Dispose(bool disposing)
    {
    }
}
