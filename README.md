# Doppelganger

A source-generated mocking library for .NET, with one way to do each thing.

[![CI](https://github.com/nwendel/Doppelganger/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/nwendel/Doppelganger/actions/workflows/ci.yml)

Mocks are generated at compile time, so setups are checked by the compiler: a wrong argument type, or a member that returns a value without Returns, doesn't build.

```csharp
var calculator = new Mock<ICalculator>();

calculator.Setup(b => b
    .Add(1, 2)
    .Returns(3));

calculator.Setup(b => b
    .Add(Any<int>(), Any<int>(v => v > 10))
    .ReturnsUsing((x, y) => x + y));

calculator.Setup(b => b
    .AddAsync(1, 2)
    .Returns(3));

var sut = new Accountant(calculator.Instance);
sut.Work();

calculator.Verify(c => c.Add(1, 2), t => t.Once);
calculator.VerifyNoOtherCalls();
```

## Packages

| Package | Description |
| --- | --- |
| Doppelganger | Mocks of interfaces and delegates, and the virtual and abstract members of non-sealed classes. |
| Doppelganger.HttpClient | Mocks of HttpClient, by request. |
| Doppelganger.Isolation | Adds the non-virtual instance members of classes, sealed classes, statics and extension methods. |

All target .NET 10. Doppelganger is built on Simulacra, and Doppelganger.Isolation on Simulacra.Isolation, which come along as dependencies.

## Documentation

- [Getting started](https://github.com/nwendel/Doppelganger/blob/main/docs/getting-started.md)
- [Cheat sheet](https://github.com/nwendel/Doppelganger/blob/main/docs/cheat-sheet.md)
- [Creating mocks](https://github.com/nwendel/Doppelganger/blob/main/docs/creating-mocks.md)
- Setup: [methods](https://github.com/nwendel/Doppelganger/blob/main/docs/setup/methods.md), [properties](https://github.com/nwendel/Doppelganger/blob/main/docs/setup/properties.md), [indexers](https://github.com/nwendel/Doppelganger/blob/main/docs/setup/indexers.md), [events](https://github.com/nwendel/Doppelganger/blob/main/docs/setup/events.md)
- [Parameter matching](https://github.com/nwendel/Doppelganger/blob/main/docs/parameter-matching.md)
- [Verify interactions](https://github.com/nwendel/Doppelganger/blob/main/docs/verify.md)
- [HttpClient](https://github.com/nwendel/Doppelganger/blob/main/docs/httpclient.md)
- [Isolation](https://github.com/nwendel/Doppelganger/blob/main/docs/isolation.md): non-virtual members, sealed classes, statics and extension methods
- [Diagnostics](https://github.com/nwendel/Doppelganger/blob/main/docs/diagnostics.md)
- [API reference](https://github.com/nwendel/Doppelganger/blob/main/docs/api.md)
