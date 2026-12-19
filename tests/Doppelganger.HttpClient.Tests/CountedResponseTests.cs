using System.Net;
using System.Net.Http.Json;

namespace Doppelganger.HttpClient.Tests;

public class CountedResponseTests
{
    [Fact]
    public async Task Returns_Counted_ThenReturnsAnswersTheRest()
    {
        var http = new HttpClientMock();
        http.Setup(r => r
            .Get("users")
            .Returns(HttpStatusCode.ServiceUnavailable, t => t.Exactly(2))
            .ThenReturns(HttpStatusCode.OK));

        Assert.Equal(
            [HttpStatusCode.ServiceUnavailable, HttpStatusCode.ServiceUnavailable, HttpStatusCode.OK, HttpStatusCode.OK],
            [await GetStatus(http, "users"), await GetStatus(http, "users"), await GetStatus(http, "users"), await GetStatus(http, "users")]);
    }

    [Fact]
    public async Task Returns_CountedChain_AnswersInOrder()
    {
        var http = new HttpClientMock();
        http.Setup(r => r
            .Get(Any<string>())
            .Throws<HttpRequestException>(t => t.Once)
            .ThenReturns(HttpStatusCode.OK, new User(1, "Ada"), t => t.Once)
            .ThenReturnsUsing(url => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(url) }, t => t.Once)
            .ThenThrowsUsing((HttpRequestMessage request) => new TimeoutException(request.RequestUri!.ToString())));

        await Assert.ThrowsAsync<HttpRequestException>(() => GetStatus(http, "users/1"));
        Assert.Equal(new User(1, "Ada"), await http.Instance.GetFromJsonAsync<User>(new Uri("users/1", UriKind.Relative), TestContext.Current.CancellationToken));
        Assert.Equal("http://localhost/report", await http.Instance.GetStringAsync(new Uri("report", UriKind.Relative), TestContext.Current.CancellationToken));
        var exception = await Assert.ThrowsAsync<TimeoutException>(() => GetStatus(http, "users/2"));
        Assert.Equal("http://localhost/users/2", exception.Message);
        await Assert.ThrowsAsync<TimeoutException>(() => GetStatus(http, "users/2"));
    }

    [Fact]
    public async Task Returns_UsedUp_FallsThroughToEarlierSetup()
    {
        var http = new HttpClientMock();
        http.Setup(r => r
            .Get("users")
            .Returns(HttpStatusCode.OK));
        http.Setup(r => r
            .Get("users")
            .Returns(HttpStatusCode.TooManyRequests, t => t.Once));

        Assert.Equal(HttpStatusCode.TooManyRequests, await GetStatus(http, "users"));
        Assert.Equal(HttpStatusCode.OK, await GetStatus(http, "users"));
        Assert.Equal(HttpStatusCode.OK, await GetStatus(http, "users"));
    }

    [Fact]
    public async Task Returns_UsedUpOnLooseMock_ReturnsNotFound()
    {
        var http = new HttpClientMock();
        http.Setup(r => r
            .Get("users")
            .Returns(HttpStatusCode.OK, t => t.Exactly(2)));

        Assert.Equal(HttpStatusCode.OK, await GetStatus(http, "users"));
        Assert.Equal(HttpStatusCode.OK, await GetStatus(http, "users"));
        Assert.Equal(HttpStatusCode.NotFound, await GetStatus(http, "users"));
    }

    [Fact]
    public async Task Returns_UsedUpOnStrictMock_Throws()
    {
        var http = new HttpClientMock(MockBehavior.Strict);
        http.Setup(r => r
            .Get("users")
            .Returns(HttpStatusCode.OK, t => t.Once));

        Assert.Equal(HttpStatusCode.OK, await GetStatus(http, "users"));
        var exception = await Assert.ThrowsAsync<MockException>(() => GetStatus(http, "users"));
        Assert.StartsWith("GET http://localhost/users was sent to a strict HttpClient mock, but its counted setups are used up.", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Returns_CountedZero_Throws()
    {
        var http = new HttpClientMock();

        var exception = Assert.Throws<MockException>(() => http.Setup(r => r
            .Get("users")
            .Returns(HttpStatusCode.OK, t => t.Exactly(0))));
        Assert.Equal("A setup step is counted once or an exact number of times, at least one, not exactly 0 times.", exception.Message);
    }

    [Fact]
    public async Task Callback_BeforeCountedResponses_RunsOnEveryAnsweredRequest()
    {
        var http = new HttpClientMock();
        var calls = 0;
        http.Setup(r => r
            .Post("users", Any<CreateUser>())
            .Callback((_, _) => calls++)
            .Returns(HttpStatusCode.Created, t => t.Once)
            .ThenReturns(HttpStatusCode.Conflict, t => t.Once));

        for (var i = 0; i < 3; i++)
        {
            await http.Instance.PostAsJsonAsync(new Uri("users", UriKind.Relative), new CreateUser("Bob"), TestContext.Current.CancellationToken);
        }

        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task ThrowsUsing_CountedRequestMessage_ThenReturnsAnswersTheRest()
    {
        var http = new HttpClientMock();
        http.Setup(r => r
            .Send(Any<HttpRequestMessage>())
            .ThrowsUsing((HttpRequestMessage request) => new HttpRequestException(request.Method.Method), t => t.Exactly(2))
            .ThenReturnsUsing((HttpRequestMessage _) => new HttpResponseMessage(HttpStatusCode.Accepted)));

        var first = await Assert.ThrowsAsync<HttpRequestException>(() => GetStatus(http, "jobs"));
        await Assert.ThrowsAsync<HttpRequestException>(() => GetStatus(http, "jobs"));
        Assert.Equal("GET", first.Message);
        Assert.Equal(HttpStatusCode.Accepted, await GetStatus(http, "jobs"));
    }

    private static async Task<HttpStatusCode> GetStatus(HttpClientMock http, string url)
    {
        var response = await http.Instance.GetAsync(new Uri(url, UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);
        return response.StatusCode;
    }
}
