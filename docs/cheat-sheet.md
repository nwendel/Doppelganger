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
var mock = new Mock<ICalculator>();                              // loose: unknown calls return defaults
var strict = new Mock<ICalculator>(MockBehavior.Strict);         // strict: unknown calls throw
var func = new Mock<Func<string, int>>();                        // delegate
var repository = new Mock<Repository>(x => x.New("Server=."));  // class, with its constructor
var isolated = new Mock<Repository>();                           // class, with Isolation: no constructor runs

ICalculator calculator = mock.Instance;                          // what the code under test gets
```

## [Methods](setup/methods.md)

```csharp
mock.Setup(b => b.Add(1, 2).Returns(3));
mock.Setup(b => b.Add(Any<int>(), Any<int>()).ReturnsUsing((x, y) => x + y));
mock.Setup(b => b.Add(0, 0).Throws<OverflowException>());
mock.Setup(b => b.Add(1, 1).Callback((x, y) => log.Add(x)).Returns(2));
mock.Setup(b => b.Clear());                                      // void: just allow it
mock.Setup(b => b.AddAsync(1, 2).Returns(3));                    // async: the result, not a task
mock.Setup(b => b.TryParse("1", out Out(1)).Returns(true));      // out parameter
```

## [Properties](setup/properties.md) and [indexers](setup/indexers.md)

```csharp
mock.Setup(b => b.Name.Returns("main"));
mock.Setup(b => b.Name.Set(Any<string?>()));
mock.Setup(b => b.Indexer(0).Returns(10));
mock.Setup(b => b.Indexer(Any<int>()).Set(5));
```

## [Events](setup/events.md)

```csharp
mock.Raise(x => x.Calculated += null, 42);
```

## [Parameter matching](parameter-matching.md)

```csharp
mock.Setup(b => b.Add(1, 2).Returns(3));                         // values
mock.Setup(b => b.Add(Any<int>(), 2).Returns(3));                // anything
mock.Setup(b => b.Add(Any<int>(v => v > 0), 2).Returns(3));      // a predicate
mock.Setup(b => b.Add(Not(0), 2).Returns(3));                    // anything but
```

## [Verify](verify.md)

```csharp
mock.Verify(c => c.Add(1, 2), Times.Once);
mock.Verify(c => c.Add(Any<int>(), Any<int>()), Times.AtLeast(2));
mock.Verify(c => c.Name.Set("total"), Times.Once);
mock.VerifyNoOtherCalls();
```

## [Isolation](isolation.md)

```csharp
using var clock = new StaticMock<DateTime>();                    // statics of a type
clock.Setup(s => s.Now.Returns(new DateTime(2026, 11, 15)));

using var file = new FileStaticMock();                           // statics of a static class
file.Setup(s => s.Exists(Any<string>()).Returns(true));
clock.Setup(s => s.TryParse("soon", out Out(DateTime.MaxValue)).Returns(true));   // out, ref and in as on any mock
isolated.Setup(b => b.Find<Customer>(1).Returns(customer));       // generic non-virtual and static methods, per type argument
clock.SetupExtension(e => e.Tomorrow.Returns(new DateTime(2026, 11, 16)));   // static extension members (C# 14)
file.VerifyExtension(e => e.ReadAllJson("a.json"), Times.Once);

var numbers = new Mock<IEnumerable<int>>();                      // extension methods called on Instance
numbers.SetupExtension(e => e.Any().Returns(true));
numbers.VerifyExtension(e => e.Any(), Times.Once);
```

## [HttpClient](httpclient.md)

```csharp
var http = new HttpClientMock();
http.Setup(r => r.Get("users/1").Returns(HttpStatusCode.OK, new User(1, "Ada")));
http.Verify(r => r.Post("users", Any<CreateUser>()), Times.Once);
```
