# Cheat sheet

Every feature in one place. Each section links to its page.

```csharp
public interface ICalculator
{
    event EventHandler<int>? Calculated;
    string? Name { get; set; }
    int this[int index] { get; set; }
    int Add(int a, int b);
    void Clear();
    bool TryParse(string text, out int value);
    Task<int> AddAsync(int a, int b);
}
```

## [Create](creating-mocks.md)

```csharp
// loose: unknown calls return defaults
var mock = new Mock<ICalculator>();

// strict: unknown calls throw
var strict = new Mock<ICalculator>(MockBehavior.Strict);

// delegate
var func = new Mock<Func<string, int>>();

// class, with its constructor
var repository = new Mock<Repository>(x => x.New("Server=."));

// class, with Isolation: no constructor runs
var isolated = new Mock<Repository>();

// what the code under test gets
ICalculator calculator = mock.Instance;
```

## [Methods](setup/methods.md)

```csharp
mock.Setup(b => b
    .Add(1, 2)
    .Returns(3));

mock.Setup(b => b
    .Add(Any<int>(), Any<int>())
    .ReturnsUsing((x, y) => x + y));

mock.Setup(b => b
    .Add(0, 0)
    .Throws<OverflowException>());

mock.Setup(b => b
    .Add(1, 1)
    .Callback((x, y) => log.Add(x))
    .Returns(2));

// 0 twice, then 3
mock.Setup(b => b
    .Add(1, 2)
    .Returns(0, t => t.Exactly(2))
    .ThenReturns(3));

// void: just allow it
mock.Setup(b => b
    .Clear());

// async: the result, not a task
mock.Setup(b => b
    .AddAsync(1, 2)
    .Returns(3));

// out parameter
mock.Setup(b => b
    .TryParse("1", out Out(1))
    .Returns(true));
```

## [Properties](setup/properties.md) and [indexers](setup/indexers.md)

```csharp
mock.Setup(b => b
    .Name
    .Returns("main"));

mock.Setup(b => b
    .Name
    .Set(Any<string?>()));

mock.Setup(b => b
    .Indexer(0)
    .Returns(10));

mock.Setup(b => b
    .Indexer(Any<int>())
    .Set(5));
```

## [Events](setup/events.md)

```csharp
mock.Raise(x => x.Calculated += null, 42);
```

## [Parameter matching](parameter-matching.md)

```csharp
// values
mock.Setup(b => b
    .Add(1, 2)
    .Returns(3));

// anything
mock.Setup(b => b
    .Add(Any<int>(), 2)
    .Returns(3));

// a predicate
mock.Setup(b => b
    .Add(Any<int>(v => v > 0), 2)
    .Returns(3));

// anything but
mock.Setup(b => b
    .Add(Not(0), 2)
    .Returns(3));
```

## [Verify](verify.md)

```csharp
mock.Verify(c => c.Add(1, 2), t => t.Once);
mock.Verify(c => c.Add(Any<int>(), Any<int>()), t => t.AtLeast(2));
mock.Verify(c => c.Name.Set("total"), t => t.Once);
mock.VerifyNoOtherCalls();
```

## [Isolation](isolation.md)

```csharp
// statics of a type
using var clock = new StaticMock<DateTime>();
clock.Setup(s => s
    .Now
    .Returns(new DateTime(2026, 11, 15)));

// statics of a static class
using var file = new FileStaticMock();
file.Setup(s => s
    .Exists(Any<string>())
    .Returns(true));

// out, ref and in as on any mock
clock.Setup(s => s
    .TryParse("soon", out Out(DateTime.MaxValue))
    .Returns(true));

// generic non-virtual and static methods, per type argument
isolated.Setup(b => b
    .Find<Customer>(1)
    .Returns(customer));

// static extension members (C# 14)
clock.SetupExtension(e => e
    .Tomorrow
    .Returns(new DateTime(2026, 11, 16)));
file.VerifyExtension(e => e.ReadAllJson("a.json"), t => t.Once);

// extension methods called on Instance
var numbers = new Mock<IEnumerable<int>>();
numbers.SetupExtension(e => e
    .Any()
    .Returns(true));
numbers.VerifyExtension(e => e.Any(), t => t.Once);
```

## [HttpClient](httpclient.md)

```csharp
var http = new HttpClientMock();
http.Setup(r => r
    .Get("users/1")
    .Returns(HttpStatusCode.OK, new User(1, "Ada")));

// 503 once, then 200
http.Setup(r => r
    .Get("health")
    .Returns(HttpStatusCode.ServiceUnavailable, t => t.Once)
    .ThenReturns(HttpStatusCode.OK));

http.Verify(r => r.Post("users", Any<CreateUser>()), t => t.Once);
```
