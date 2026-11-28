using System.Net;
using System.Net.Http.Json;

namespace Doppelganger.HttpClient.Tests;

public class ResponseTests
{
    [Fact]
    public async Task Returns_Status_HasEmptyBody()
    {
        var http = new HttpClientMock();
        http.Setup(r => r.Get("users").Returns(HttpStatusCode.Accepted));

        var response = await http.Instance.GetAsync(new Uri("users", UriKind.Relative), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal(string.Empty, await response.Content.ReadAsStringAsync(cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Returns_Json_UsesWebDefaults()
    {
        var http = new HttpClientMock();
        http.Setup(r => r.Get("users/1").Returns(HttpStatusCode.OK, new User(1, "Ada")));

        var response = await http.Instance.GetAsync(new Uri("users/1", UriKind.Relative), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("""{"id":1,"name":"Ada"}""", await response.Content.ReadAsStringAsync(cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Returns_Response_KnowsItsRequest()
    {
        var http = new HttpClientMock();
        http.Setup(r => r.Get("users").Returns(HttpStatusCode.OK));

        var response = await http.Instance.GetAsync(new Uri("users", UriKind.Relative), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(new Uri("http://localhost/users"), response.RequestMessage?.RequestUri);
    }

    [Fact]
    public async Task ReturnsUsing_Get_GetsTheUrl()
    {
        var http = new HttpClientMock();
        http.Setup(r => r.Get(Any<string>()).ReturnsUsing(url => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(url) }));

        var text = await http.Instance.GetStringAsync(new Uri("report", UriKind.Relative), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("http://localhost/report", text);
    }

    [Fact]
    public async Task ReturnsUsing_Post_GetsTheUrlAndTheBody()
    {
        var http = new HttpClientMock();
        http.Setup(r => r.Post("users", Any<CreateUser>())
            .ReturnsUsing((url, body) => new HttpResponseMessage(HttpStatusCode.Created) { Content = JsonContent.Create(new User(7, body.Name)) }));

        var response = await http.Instance.PostAsJsonAsync(new Uri("users", UriKind.Relative), new CreateUser("Bob"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(new User(7, "Bob"), await response.Content.ReadFromJsonAsync<User>(cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ReturnsUsing_Send_GetsRequestWithReadableContent()
    {
        var http = new HttpClientMock();
        http.Setup(r => r.Send(Any<HttpRequestMessage>(m => m.Method == HttpMethod.Post))
            .ReturnsUsing(request => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(request.Content!.ReadAsStringAsync().Result) }));

        using var content = new StringContent("hello");
        var response = await http.Instance.PostAsync(new Uri("echo", UriKind.Relative), content, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("hello", await response.Content.ReadAsStringAsync(cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ReturnsUsing_RequestMessageParameter_GetsTheRequest()
    {
        var http = new HttpClientMock();
        http.Setup(r => r.Get("users").ReturnsUsing((HttpRequestMessage request) => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(request.Method.Method) }));

        var text = await http.Instance.GetStringAsync(new Uri("users", UriKind.Relative), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("GET", text);
    }

    [Fact]
    public async Task ReturnsUsing_RequestWithBody_TakesBothDelegateForms()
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
    public async Task ThrowsUsing_RequestMessageParameter_GetsTheRequest()
    {
        var http = new HttpClientMock();
        http.Setup(r => r.Delete(Any<string>()).ThrowsUsing((HttpRequestMessage request) => new HttpRequestException(request.Method.Method)));

        var exception = await Assert.ThrowsAsync<HttpRequestException>(() => http.Instance.DeleteAsync(new Uri("x", UriKind.Relative), cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal("DELETE", exception.Message);
    }

    [Fact]
    public async Task Callback_WithReturns_RunsBeforeTheResponse()
    {
        var http = new HttpClientMock();
        CreateUser? saved = null;
        http.Setup(r => r.Post("users", Any<CreateUser>()).Callback((_, body) => saved = body).Returns(HttpStatusCode.Created));

        await http.Instance.PostAsJsonAsync(new Uri("users", UriKind.Relative), new CreateUser("Bob"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(new CreateUser("Bob"), saved);
    }

    [Fact]
    public async Task Throws_Exception_ReturnsFaultedTask()
    {
        var http = new HttpClientMock();
        http.Setup(r => r.Get("users").Throws(new HttpRequestException("down")));

        var task = http.Instance.GetAsync(new Uri("users", UriKind.Relative), cancellationToken: TestContext.Current.CancellationToken);

        var exception = await Assert.ThrowsAsync<HttpRequestException>(() => task);
        Assert.Equal("down", exception.Message);
    }

    [Fact]
    public async Task Throws_ExceptionType_ThrowsIt()
    {
        var http = new HttpClientMock();
        http.Setup(r => r.Delete("users/1").Throws<TaskCanceledException>());

        await Assert.ThrowsAsync<TaskCanceledException>(() => http.Instance.DeleteAsync(new Uri("users/1", UriKind.Relative), cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ThrowsUsing_Get_GetsTheUrl()
    {
        var http = new HttpClientMock();
        http.Setup(r => r.Get(Any<string>()).ThrowsUsing(url => new HttpRequestException(url)));

        var exception = await Assert.ThrowsAsync<HttpRequestException>(() => http.Instance.GetAsync(new Uri("x", UriKind.Relative), cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal("http://localhost/x", exception.Message);
    }

    [Fact]
    public async Task ThrowsUsing_NoParameters_Throws()
    {
        var http = new HttpClientMock();
        http.Setup(r => r.Get("x").ThrowsUsing(() => new InvalidOperationException()));

        await Assert.ThrowsAsync<InvalidOperationException>(() => http.Instance.GetAsync(new Uri("x", UriKind.Relative), cancellationToken: TestContext.Current.CancellationToken));
    }
}
