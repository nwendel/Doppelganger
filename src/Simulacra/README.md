# Simulacra

[![CI](https://github.com/nwendel/Doppelganger/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/nwendel/Doppelganger/actions/workflows/ci.yml)

Source-generated proxies for .NET, used by [Doppelganger](https://www.nuget.org/packages/Doppelganger). Every simulacrum is generated at compile time; nothing is emitted at runtime.

```csharp
var calculator = Simulacrum.Create<ICalculator>(new DefaultValueBehavior());
```
