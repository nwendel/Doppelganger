# HttpClient

Use `new HttpClientMock()` from the `Doppelganger.HttpClient` package to mock `HttpClient` by request: method, URL and
JSON body.

```csharp
var http = new HttpClientMock();

http.Setup(r => r
    .Get("users/1")
    .Returns(HttpStatusCode.OK, new User(1, "Ada")));

http.Setup(r => r
    .Post("users", Any<CreateUser>(u => u.Name == "Bob"))
    .Returns(HttpStatusCode.Created));

http.Setup(r => r
    .Delete(Any<string>())
    .Throws<HttpRequestException>());

var sut = new UserService(http.Instance);
await sut.Rename(1, "Ada L");

http.Verify(r => r.Put("users/1", Any<UpdateUser>()), t => t.Once);
http.VerifyNoOtherCalls();
```

## HttpClientMock

| Member | Description |
|---|---|
| `HttpClientMock(MockBehavior behavior = Loose)` | Creates a mock. |
| `HttpClient Instance` | The client to pass to the code under test. Its base address is `http://localhost/`. |
| `void Setup(Func<IMockedRequests, ICompletedSetup> setup)` | Sets up the response to one request. |
| `void Verify(Func<IMockedRequests, ICall> call, Func<IVerifyTimes, Times> times)` | Checks how many times a request was sent. |
| `void VerifyNoOtherCalls()` | Checks that every request was matched by an earlier `Verify`. |

A loose mock answers requests without a setup with `404 Not Found`. A strict mock throws a `MockException`.

Disposing `Instance` does nothing, so a mocked `IHttpClientFactory` can return it more than once.

## Requests

| Method | Matches |
|---|---|
| `Get(string url)` | A `GET` to `url`. |
| `Delete(string url)` | A `DELETE` to `url`. |
| `Post<T>(string url, T body)` | A `POST` to `url` with a JSON body. |
| `Put<T>(string url, T body)` | A `PUT` to `url` with a JSON body. |
| `Patch<T>(string url, T body)` | A `PATCH` to `url` with a JSON body. |
| `Send(HttpRequestMessage request)` | Any request. Takes a matcher: `Send(Any<HttpRequestMessage>(m => ...))`. |

URLs are absolute, or relative to `http://localhost/`, and include the query string.

A plain body matches when it serializes to the same JSON as the request's body, so anonymous objects work. A matcher
such as `Any<CreateUser>(u => ...)` gets the body deserialized to its type. JSON uses the web defaults.

## Responses

| Method | Description |
|---|---|
| `Returns(HttpStatusCode status)` | Responds with `status` and an empty body. |
| `Returns<T>(HttpStatusCode status, T content)` | Responds with `status` and `content` as JSON. |
| `ReturnsUsing(...)` | Responds with the `HttpResponseMessage` a function creates. |
| `Throws(Exception exception)`, `Throws<TException>()`, `ThrowsUsing(...)` | Returns a faulted task. |
| `Callback(...)` | Runs before the response, which must follow. |

The responses also take a count as a last argument, such as `Returns(HttpStatusCode.ServiceUnavailable, t => t.Once)`;
see [Counted responses](#counted-responses).

`ReturnsUsing`, `ThrowsUsing` and `Callback` take either the request's parameters or the `HttpRequestMessage`:

```csharp
http.Setup(r => r
    .Post("users", Any<CreateUser>())
    .Callback((url, body) => created = body)
    .Returns(HttpStatusCode.Created));

http.Setup(r => r
    .Get("report")
    .ReturnsUsing((HttpRequestMessage request) =>
        new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("a,b") }));
```

## Counted responses

Give a response a count to answer only that many requests. `Then` responses answer the requests after it, and a
response without a count answers every request from then on.

```csharp
// 503 twice, then the user
http.Setup(r => r
    .Get("users/1")
    .Returns(HttpStatusCode.ServiceUnavailable, t => t.Exactly(2))
    .ThenReturns(HttpStatusCode.OK, new User(1, "Ada")));

// fails once, 201 once, then falls through
http.Setup(r => r
    .Post("users", Any<CreateUser>())
    .Throws<HttpRequestException>(t => t.Once)
    .ThenReturns(HttpStatusCode.Created, t => t.Once));
```

`Returns`, `ReturnsUsing`, `Throws` and `ThrowsUsing` take a count, and so do their `Then` forms. A count is
`t => t.Once` or `t => t.Exactly(n)`. `ThenReturns` and the other `Then` responses only follow a counted response.

Once the last counted response is used up, the setup no longer applies. The request falls through to an earlier setup
that matches, or else to the mock's default: a loose mock returns `404 Not Found` and a strict mock throws.

```csharp
http.Setup(r => r
    .Get("users")
    .Returns(HttpStatusCode.OK));

// 429 once, then 200 from the setup above
http.Setup(r => r
    .Get("users")
    .Returns(HttpStatusCode.TooManyRequests, t => t.Once));
```

A `Callback` before the first response runs on every request the setup answers.
