# Doppelganger

A source-generated mocking library for .NET, with one way to do each thing.

Mocks are generated at compile time, so setups are checked by the compiler: a wrong argument type, or a member that
returns a value without `Returns`, doesn't build.

```csharp
var calculator = new Mock<ICalculator>();

calculator.Setup(b => b.Add(1, 2).Returns(3));
calculator.Setup(b => b.Add(Any<int>(), Any<int>(v => v > 10)).ReturnsUsing((x, y) => x + y));
calculator.Setup(b => b.AddAsync(1, 2).Returns(3));

var sut = new Accountant(calculator.Instance);
sut.Work();

calculator.Verify(c => c.Add(1, 2), Times.Once);
calculator.VerifyNoOtherCalls();
```

## Packages

| Package | |
|---|---|
| `Doppelganger` | Mocks of interfaces and delegates, and the virtual and abstract members of non-sealed classes. |
| `Doppelganger.HttpClient` | Mocks of `HttpClient`, by request. |
| `Doppelganger.Isolation` | Adds the non-virtual instance members of classes, sealed classes, statics and extension methods. |

All target .NET 10. Doppelganger is built on `Simulacra`, and Doppelganger.Isolation on `Simulacra.Isolation`, which
come along as dependencies.

## Documentation

- [Getting started](docs/getting-started.md)
- [Cheat sheet](docs/cheat-sheet.md)
- [Creating mocks](docs/creating-mocks.md)
- Setup: [methods](docs/setup/methods.md), [properties](docs/setup/properties.md), [indexers](docs/setup/indexers.md), [events](docs/setup/events.md)
- [Parameter matching](docs/parameter-matching.md)
- [Verify interactions](docs/verify.md)
- [HttpClient](docs/httpclient.md)
- [Isolation](docs/isolation.md): non-virtual members, sealed classes, statics and extension methods
- [Diagnostics](docs/diagnostics.md)
- [API reference](docs/api.md)
