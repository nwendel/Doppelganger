using System.Net;
using System.Net.Http.Json;

namespace Doppelganger.HttpClient.Tests;

public class ResponseTests
{
    [Fact]
    public async Task Returns_status_has_an_empty_body()
    {
        var http = new HttpClientMock();
        http.Setup(r => r.Get("users").Returns(HttpStatusCode.Accepted));

        var response = await http.Instance.GetAsync(new Uri("users", UriKind.Relative), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal(string.Empty, await response.Content.ReadAsStringAsync(cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Returns_json_uses_web_defaults()
    {
        var http = new HttpClientMock();
        http.Setup(r => r.Get("users/1").Returns(HttpStatusCode.OK, new User(1, "Ada")));

        var response = await http.Instance.GetAsync(new Uri("users/1", UriKind.Relative), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("""{"id":1,"name":"Ada"}""", await response.Content.ReadAsStringAsync(cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Response_knows_its_request()
    {
        var http = new HttpClientMock();
        http.Setup(r => r.Get("users").Returns(HttpStatusCode.OK));

        var response = await http.Instance.GetAsync(new Uri("users", UriKind.Relative), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(new Uri("http://localhost/users"), response.RequestMessage?.RequestUri);
    }

    [Fact]
    public async Task ReturnsUsing_gets_the_url()
    {
        var http = new HttpClientMock();
        http.Setup(r => r.Get(Any<string>()).ReturnsUsing(url => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(url) }));

        var text = await http.Instance.GetStringAsync(new Uri("report", UriKind.Relative), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("http://localhost/report", text);
    }

    [Fact]
    public async Task ReturnsUsing_gets_the_url_and_the_body()
    {
        var http = new HttpClientMock();
        http.Setup(r => r.Post("users", Any<CreateUser>())
            .ReturnsUsing((url, body) => new HttpResponseMessage(HttpStatusCode.Created) { Content = JsonContent.Create(new User(7, body.Name)) }));

        var response = await http.Instance.PostAsJsonAsync(new Uri("users", UriKind.Relative), new CreateUser("Bob"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(new User(7, "Bob"), await response.Content.ReadFromJsonAsync<User>(cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Send_ReturnsUsing_gets_the_request_with_readable_content()
    {
        var http = new HttpClientMock();
        http.Setup(r => r.Send(Any<HttpRequestMessage>(m => m.Method == HttpMethod.Post))
            .ReturnsUsing(request => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(request.Content!.ReadAsStringAsync().Result) }));

        using var content = new StringContent("hello");
        var response = await http.Instance.PostAsync(new Uri("echo", UriKind.Relative), content, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("hello", await response.Content.ReadAsStringAsync(cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ReturnsUsing_with_a_typed_parameter_gets_the_request()
    {
        var http = new HttpClientMock();
        http.Setup(r => r.Get("users").ReturnsUsing((HttpRequestMessage request) => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(request.Method.Method) }));

        var text = await http.Instance.GetStringAsync(new Uri("users", UriKind.Relative), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("GET", text);
    }

    [Fact]
    public async Task Request_with_a_body_takes_both_delegate_forms()
    {
        var http = new HttpClientMock();
        string? contentType = null;
        http.Setup(r => r.Post("users", Any<CreateUser>())
            .Callback(request => contentType = request.Content!.Headers.ContentType!.MediaType)
            .ReturnsUsing(request => new HttpResponseMessage(HttpStatusCode.Created) { Content = new StringContent(request.Content!.ReadAsStringAsync().Result) }));

        var response = await http.Instance.PostAsJsonAsync(new Uri("users", UriKind.Relative), new CreateUser("Bob"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("application/json", contentType);
        Assert.Equal("""{"name":"Bob"}""", await response.Content.ReadAsStringAsync(cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ThrowsUsing_with_a_typed_parameter_gets_the_request()
    {
        var http = new HttpClientMock();
        http.Setup(r => r.Delete(Any<string>()).ThrowsUsing((HttpRequestMessage request) => new HttpRequestException(request.Method.Method)));

        var exception = await Assert.ThrowsAsync<HttpRequestException>(() => http.Instance.DeleteAsync(new Uri("x", UriKind.Relative), cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal("DELETE", exception.Message);
    }

    [Fact]
    public async Task Callback_runs_before_the_response()
    {
        var http = new HttpClientMock();
        CreateUser? saved = null;
        http.Setup(r => r.Post("users", Any<CreateUser>()).Callback((_, body) => saved = body).Returns(HttpStatusCode.Created));

        await http.Instance.PostAsJsonAsync(new Uri("users", UriKind.Relative), new CreateUser("Bob"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(new CreateUser("Bob"), saved);
    }

    [Fact]
    public async Task Throws_returns_a_faulted_task()
    {
        var http = new HttpClientMock();
        http.Setup(r => r.Get("users").Throws(new HttpRequestException("down")));

        var task = http.Instance.GetAsync(new Uri("users", UriKind.Relative), cancellationToken: TestContext.Current.CancellationToken);

        var exception = await Assert.ThrowsAsync<HttpRequestException>(() => task);
        Assert.Equal("down", exception.Message);
    }

    [Fact]
    public async Task Throws_of_type()
    {
        var http = new HttpClientMock();
        http.Setup(r => r.Delete("users/1").Throws<TaskCanceledException>());

        await Assert.ThrowsAsync<TaskCanceledException>(() => http.Instance.DeleteAsync(new Uri("users/1", UriKind.Relative), cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ThrowsUsing_gets_the_url()
    {
        var http = new HttpClientMock();
        http.Setup(r => r.Get(Any<string>()).ThrowsUsing(url => new HttpRequestException(url)));

        var exception = await Assert.ThrowsAsync<HttpRequestException>(() => http.Instance.GetAsync(new Uri("x", UriKind.Relative), cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal("http://localhost/x", exception.Message);
    }

    [Fact]
    public async Task ThrowsUsing_without_arguments()
    {
        var http = new HttpClientMock();
        http.Setup(r => r.Get("x").ThrowsUsing(() => new InvalidOperationException()));

        await Assert.ThrowsAsync<InvalidOperationException>(() => http.Instance.GetAsync(new Uri("x", UriKind.Relative), cancellationToken: TestContext.Current.CancellationToken));
    }
}
