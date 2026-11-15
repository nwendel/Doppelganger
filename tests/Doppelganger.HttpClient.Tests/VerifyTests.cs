using System.Net;
using System.Net.Http.Json;

namespace Doppelganger.HttpClient.Tests;

public class VerifyTests
{
    [Fact]
    public async Task Verify_counts_matching_requests()
    {
        var http = new HttpClientMock();

        await http.Instance.GetAsync(new Uri("users", UriKind.Relative), cancellationToken: TestContext.Current.CancellationToken);
        await http.Instance.GetAsync(new Uri("users", UriKind.Relative), cancellationToken: TestContext.Current.CancellationToken);

        http.Verify(r => r.Get("users"), Times.Exactly(2));
        http.Verify(r => r.Get("other"), Times.Never);
    }

    [Fact]
    public async Task Verify_with_a_body_matcher()
    {
        var http = new HttpClientMock();

        await http.Instance.PostAsJsonAsync(new Uri("users", UriKind.Relative), new CreateUser("Bob"), cancellationToken: TestContext.Current.CancellationToken);

        http.Verify(r => r.Post("users", Any<CreateUser>(u => u.Name == "Bob")), Times.Once);
        http.Verify(r => r.Post("users", new CreateUser("Bob")), Times.Once);
    }

    [Fact]
    public async Task Verify_failure_lists_the_requests_sent()
    {
        var http = new HttpClientMock();
        await http.Instance.PostAsJsonAsync(new Uri("users", UriKind.Relative), new CreateUser("Eve"), cancellationToken: TestContext.Current.CancellationToken);

        var exception = Assert.Throws<MockException>(() => http.Verify(r => r.Post("users", Any<CreateUser>(u => u.Name == "Bob")), Times.Once));

        Assert.Contains("Expected POST users Any<CreateUser>(u => u.Name == \"Bob\") to be sent exactly once, but it was sent 0 times.", exception.Message, StringComparison.Ordinal);
        Assert.Contains("POST http://localhost/users {\"name\":\"Eve\"}", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task VerifyNoOtherCalls_fails_for_unverified_requests()
    {
        var http = new HttpClientMock();
        await http.Instance.GetAsync(new Uri("users", UriKind.Relative), cancellationToken: TestContext.Current.CancellationToken);
        await http.Instance.DeleteAsync(new Uri("users/1", UriKind.Relative), cancellationToken: TestContext.Current.CancellationToken);
        http.Verify(r => r.Get("users"), Times.Once);

        var exception = Assert.Throws<MockException>(http.VerifyNoOtherCalls);

        Assert.Contains("DELETE http://localhost/users/1", exception.Message, StringComparison.Ordinal);
        http.Verify(r => r.Delete(Any<string>()), Times.Once);
        http.VerifyNoOtherCalls();
    }
}
