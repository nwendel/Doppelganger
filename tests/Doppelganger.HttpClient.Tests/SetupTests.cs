using System.Net;
using System.Net.Http.Json;

namespace Doppelganger.HttpClient.Tests;

public class SetupTests
{
    [Fact]
    public async Task Setup_Get_ReturnsJson()
    {
        var http = new HttpClientMock();
        http.Setup(r => r.Get("https://api.example.com/users/1").Returns(HttpStatusCode.OK, new User(1, "Ada")));

        var user = await http.Instance.GetFromJsonAsync<User>(new Uri("https://api.example.com/users/1"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(new User(1, "Ada"), user);
    }

    [Fact]
    public async Task Setup_RelativeUrl_ResolvesAgainstBaseAddress()
    {
        var http = new HttpClientMock();
        http.Setup(r => r.Get("users/1").Returns(HttpStatusCode.NoContent));

        var response = await http.Instance.GetAsync(new Uri("users/1", UriKind.Relative), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task Setup_RelativeUrl_FollowsChangedBaseAddress()
    {
        var http = new HttpClientMock();
        http.Instance.BaseAddress = new Uri("https://api.example.com/v2/");
        http.Setup(r => r.Get("users").Returns(HttpStatusCode.Accepted));

        var response = await http.Instance.GetAsync(new Uri("https://api.example.com/v2/users"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
    }

    [Fact]
    public async Task Setup_QueryString_IsPartOfTheUrl()
    {
        var http = new HttpClientMock();
        http.Setup(r => r.Get("users?page=2").Returns(HttpStatusCode.OK));

        Assert.Equal(HttpStatusCode.OK, (await http.Instance.GetAsync(new Uri("users?page=2", UriKind.Relative), cancellationToken: TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await http.Instance.GetAsync(new Uri("users?page=3", UriKind.Relative), cancellationToken: TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task Setup_UrlMatcher_GetsTheAbsoluteUrl()
    {
        var http = new HttpClientMock();
        http.Setup(r => r.Get(Any<string>(u => u.StartsWith("http://localhost/users/", StringComparison.Ordinal))).Returns(HttpStatusCode.OK));

        var response = await http.Instance.GetAsync(new Uri("users/42", UriKind.Relative), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Setup_NotUrl_ResolvesAgainstBaseAddress()
    {
        var http = new HttpClientMock();
        http.Instance.BaseAddress = new Uri("https://api.example.com/v2/");
        http.Setup(r => r.Get(Not("health")).Returns(HttpStatusCode.OK));

        Assert.Equal(HttpStatusCode.OK, (await http.Instance.GetAsync(new Uri("users", UriKind.Relative), cancellationToken: TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await http.Instance.GetAsync(new Uri("https://other.example.com/health"), cancellationToken: TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await http.Instance.GetAsync(new Uri("health", UriKind.Relative), cancellationToken: TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await http.Instance.GetAsync(new Uri("https://api.example.com/v2/health"), cancellationToken: TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task Setup_DifferentHttpMethod_DoesNotMatch()
    {
        var http = new HttpClientMock();
        http.Setup(r => r.Delete("users/1").Returns(HttpStatusCode.NoContent));

        Assert.Equal(HttpStatusCode.NotFound, (await http.Instance.GetAsync(new Uri("users/1", UriKind.Relative), cancellationToken: TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await http.Instance.DeleteAsync(new Uri("users/1", UriKind.Relative), cancellationToken: TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task Setup_PostBody_MatchesAsJson()
    {
        var http = new HttpClientMock();
        http.Setup(r => r.Post("users", new CreateUser("Bob")).Returns(HttpStatusCode.Created, new User(2, "Bob")));

        var created = await http.Instance.PostAsJsonAsync(new Uri("users", UriKind.Relative), new CreateUser("Bob"), cancellationToken: TestContext.Current.CancellationToken);
        var other = await http.Instance.PostAsJsonAsync(new Uri("users", UriKind.Relative), new CreateUser("Eve"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(new User(2, "Bob"), await created.Content.ReadFromJsonAsync<User>(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(HttpStatusCode.NotFound, other.StatusCode);
    }

    [Fact]
    public async Task Setup_AnonymousBody_MatchesAsJson()
    {
        var http = new HttpClientMock();
        http.Setup(r => r.Put("users/1", new { name = "Ada L" }).Returns(HttpStatusCode.NoContent));

        var response = await http.Instance.PutAsJsonAsync(new Uri("users/1", UriKind.Relative), new CreateUser("Ada L"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task Setup_BodyPredicate_GetsDeserializedBody()
    {
        var http = new HttpClientMock();
        http.Setup(r => r.Patch("users/1", Any<CreateUser>(u => u.Name.StartsWith('A'))).Returns(HttpStatusCode.OK));

        Assert.Equal(HttpStatusCode.OK, (await http.Instance.PatchAsJsonAsync(new Uri("users/1", UriKind.Relative), new CreateUser("Ann"), cancellationToken: TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await http.Instance.PatchAsJsonAsync(new Uri("users/1", UriKind.Relative), new CreateUser("Bob"), cancellationToken: TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task Setup_AnyBody_NeedsJsonBody()
    {
        var http = new HttpClientMock();
        http.Setup(r => r.Post("users", Any<CreateUser>()).Returns(HttpStatusCode.Created));

        Assert.Equal(HttpStatusCode.Created, (await http.Instance.PostAsJsonAsync(new Uri("users", UriKind.Relative), new CreateUser("x"), cancellationToken: TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await http.Instance.PostAsync(new Uri("users", UriKind.Relative), null, cancellationToken: TestContext.Current.CancellationToken)).StatusCode);
        using var text = new StringContent("not json");
        Assert.Equal(HttpStatusCode.NotFound, (await http.Instance.PostAsync(new Uri("users", UriKind.Relative), text, cancellationToken: TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task Setup_UrlAndBodyMatchers_MatchTogether()
    {
        var http = new HttpClientMock();
        http.Setup(r => r.Post(Any<string>(), Any<CreateUser>(u => u.Name == "Bob")).Returns(HttpStatusCode.Created));

        var response = await http.Instance.PostAsJsonAsync(new Uri("anything", UriKind.Relative), new CreateUser("Bob"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task Setup_Send_MatchesTheRequestMessage()
    {
        var http = new HttpClientMock();
        http.Setup(r => r.Get("users").Returns(HttpStatusCode.OK));
        http.Setup(r => r.Send(Any<HttpRequestMessage>(m => m.Headers.Authorization == null)).Returns(HttpStatusCode.Unauthorized));

        var anonymous = await http.Instance.GetAsync(new Uri("users", UriKind.Relative), cancellationToken: TestContext.Current.CancellationToken);
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("users", UriKind.Relative));
        request.Headers.Authorization = new("Bearer", "token");
        var authorized = await http.Instance.SendAsync(request, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal(HttpStatusCode.OK, authorized.StatusCode);
    }

    [Fact]
    public void Setup_SendWithoutMatcher_Throws()
    {
        var http = new HttpClientMock();
        using var request = new HttpRequestMessage();

        Assert.Throws<MockException>(() => http.Setup(r => r.Send(request).Returns(HttpStatusCode.OK)));
    }

    [Fact]
    public async Task Setup_SeveralMatching_LatestWins()
    {
        var http = new HttpClientMock();
        http.Setup(r => r.Get(Any<string>()).Returns(HttpStatusCode.OK));
        http.Setup(r => r.Get("users/1").Returns(HttpStatusCode.Gone));

        Assert.Equal(HttpStatusCode.Gone, (await http.Instance.GetAsync(new Uri("users/1", UriKind.Relative), cancellationToken: TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await http.Instance.GetAsync(new Uri("users/2", UriKind.Relative), cancellationToken: TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task Setup_RepeatedRequests_AreNotUsedUp()
    {
        var http = new HttpClientMock();
        http.Setup(r => r.Get("users").Returns(HttpStatusCode.OK, new[] { new User(1, "Ada") }));

        var first = await http.Instance.GetFromJsonAsync<User[]>(new Uri("users", UriKind.Relative), cancellationToken: TestContext.Current.CancellationToken);
        var second = await http.Instance.GetFromJsonAsync<User[]>(new Uri("users", UriKind.Relative), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(first, second);
    }

    [Fact]
    public async Task Dispose_Client_DoesNothing()
    {
        var http = new HttpClientMock();
        http.Setup(r => r.Get("users").Returns(HttpStatusCode.OK));

        http.Instance.Dispose();

        Assert.Equal(HttpStatusCode.OK, (await http.Instance.GetAsync(new Uri("users", UriKind.Relative), cancellationToken: TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public void Setup_LambdaWithoutOneRequest_Throws()
    {
        var http = new HttpClientMock();
        ICompletedSetup? made = null;
        http.Setup(r => made = r.Get("a").Returns(HttpStatusCode.OK));

        Assert.Throws<MockException>(() => http.Setup(_ => made!));
    }
}
