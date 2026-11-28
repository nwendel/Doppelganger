using System.Net;

namespace Doppelganger.HttpClient.Tests;

public class BehaviorTests
{
    [Fact]
    public async Task Loose_RequestWithoutSetup_ReturnsNotFound()
    {
        var http = new HttpClientMock();

        var response = await http.Instance.GetAsync(new Uri("users", UriKind.Relative), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task New_TargetTyped_CreatesMock()
    {
        HttpClientMock http = new();
        http.Setup(r => r.Get("users").Returns(HttpStatusCode.OK));

        var response = await http.Instance.GetAsync(new Uri("users", UriKind.Relative), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Strict_RequestWithoutSetup_Throws()
    {
        var http = new HttpClientMock(MockBehavior.Strict);
        http.Setup(r => r.Get("users/1").Returns(HttpStatusCode.OK));

        var exception = await Assert.ThrowsAsync<MockException>(() => http.Instance.GetAsync(new Uri("users/2", UriKind.Relative), cancellationToken: TestContext.Current.CancellationToken));

        Assert.Contains("GET http://localhost/users/2 was sent to a strict HttpClient mock", exception.Message, StringComparison.Ordinal);
        Assert.Contains("GET users/1", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Instance_FromMockedFactory_SendsThroughTheMock()
    {
        var http = new HttpClientMock();
        http.Setup(r => r.Get("ping").Returns(HttpStatusCode.OK));
        var factory = new Mock<IApiClientFactory>();
        factory.Setup(f => f.CreateClient(Any<string>()).Returns(http.Instance));

        for (var i = 0; i < 2; i++)
        {
            using var client = factory.Instance.CreateClient("api");
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(new Uri("ping", UriKind.Relative), cancellationToken: TestContext.Current.CancellationToken)).StatusCode);
        }
    }
}
