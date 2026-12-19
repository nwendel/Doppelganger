using System.Net;
using System.Net.Http.Json;

namespace Doppelganger.HttpClient.Tests;

public class VerifyTests
{
    [Fact]
    public async Task Verify_MatchingRequests_AreCounted()
    {
        var http = new HttpClientMock();

        await http.Instance.GetAsync(new Uri("users", UriKind.Relative), cancellationToken: TestContext.Current.CancellationToken);
        await http.Instance.GetAsync(new Uri("users", UriKind.Relative), cancellationToken: TestContext.Current.CancellationToken);

        http.Verify(r => r.Get("users"), t => t.Exactly(2));
        http.Verify(r => r.Get("other"), t => t.Never);
    }

    [Fact]
    public async Task Verify_BodyMatcher_MatchesBody()
    {
        var http = new HttpClientMock();

        await http.Instance.PostAsJsonAsync(new Uri("users", UriKind.Relative), new CreateUser("Bob"), cancellationToken: TestContext.Current.CancellationToken);

        http.Verify(r => r.Post("users", Any<CreateUser>(u => u.Name == "Bob")), t => t.Once);
        http.Verify(r => r.Post("users", new CreateUser("Bob")), t => t.Once);
    }

    [Fact]
    public async Task Verify_Failure_ListsTheRequestsSent()
    {
        var http = new HttpClientMock();
        await http.Instance.PostAsJsonAsync(new Uri("users", UriKind.Relative), new CreateUser("Eve"), cancellationToken: TestContext.Current.CancellationToken);

        var exception = Assert.Throws<MockException>(() => http.Verify(r => r.Post("users", Any<CreateUser>(u => u.Name == "Bob")), t => t.Once));

        Assert.Contains("Expected POST users Any<CreateUser>(u => u.Name == \"Bob\") to be sent exactly once, but it was sent 0 times.", exception.Message, StringComparison.Ordinal);
        Assert.Contains("POST http://localhost/users {\"name\":\"Eve\"}", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task VerifyNoOtherCalls_UnverifiedRequests_Fails()
    {
        var http = new HttpClientMock();
        await http.Instance.GetAsync(new Uri("users", UriKind.Relative), cancellationToken: TestContext.Current.CancellationToken);
        await http.Instance.DeleteAsync(new Uri("users/1", UriKind.Relative), cancellationToken: TestContext.Current.CancellationToken);
        http.Verify(r => r.Get("users"), t => t.Once);

        var exception = Assert.Throws<MockException>(http.VerifyNoOtherCalls);

        Assert.Contains("DELETE http://localhost/users/1", exception.Message, StringComparison.Ordinal);
        http.Verify(r => r.Delete(Any<string>()), t => t.Once);
        http.VerifyNoOtherCalls();
    }
}
