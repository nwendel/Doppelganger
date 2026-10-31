using System.Diagnostics.CodeAnalysis;

namespace Doppelganger.Http;

/// <summary>
/// The mock's client. Disposing it does nothing, so code under test that disposes its clients can be given it again.
/// </summary>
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
