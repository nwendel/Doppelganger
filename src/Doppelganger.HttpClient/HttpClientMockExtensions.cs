using System.Diagnostics.CodeAnalysis;

namespace Doppelganger;

/// <summary>
/// Adds <c>Mock.OfHttpClient()</c>.
/// </summary>
[SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "An extension block, not a nested type")]
public static class HttpClientMockExtensions
{
    extension(Mock)
    {
        /// <summary>
        /// Creates a mock of <see cref="HttpClient"/>. Configure and check it through the returned
        /// <see cref="HttpClientMock"/>, and pass <see cref="HttpClientMock.Instance"/> to the code under test.
        /// </summary>
        public static HttpClientMock OfHttpClient(MockBehavior behavior = MockBehavior.Loose) => new(behavior);
    }
}
