using System.Net;

namespace Doppelganger.HttpClient.Tests;

public class BehaviorTests
{
    [Fact]
    public async Task Loose_answers_requests_without_a_setup_with_not_found()
    {
        var http = new HttpClientMock();

        var response = await http.Instance.GetAsync(new Uri("users", UriKind.Relative), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Can_be_created_with_a_target_typed_new()
    {
        HttpClientMock http = new();
        http.Setup(r => r.Get("users").Returns(HttpStatusCode.OK));

        var response = await http.Instance.GetAsync(new Uri("users", UriKind.Relative), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Strict_throws_for_requests_without_a_setup()
    {
        var http = new HttpClientMock(MockBehavior.Strict);
        http.Setup(r => r.Get("users/1").Returns(HttpStatusCode.OK));

        var exception = await Assert.ThrowsAsync<MockException>(() => http.Instance.GetAsync(new Uri("users/2", UriKind.Relative), cancellationToken: TestContext.Current.CancellationToken));

        Assert.Contains("GET http://localhost/users/2 was sent to a strict HttpClient mock", exception.Message, StringComparison.Ordinal);
        Assert.Contains("GET users/1", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Can_be_handed_out_by_a_mocked_factory()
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
