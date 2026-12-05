# Indexers

Use `b.Indexer(key)` to set up an indexer, since C# has no syntax to name one.

```csharp
calculator.Setup(b => b
    .Indexer(0)
    .Returns(10));

calculator.Setup(b => b
    .Indexer(Any<int>())
    .Set(5));
```

## Getters

The keys take values or matchers, and the getter takes the same responses as a method. Delegates get the keys.

```csharp
calculator.Setup(b => b
    .Indexer(0)
    .Returns(10));

calculator.Setup(b => b
    .Indexer(Any<int>(i => i > 0))
    .ReturnsUsing(i => i * 10));

calculator.Setup(b => b
    .Indexer(Any<int>(i => i < 0))
    .ThrowsUsing(i => new ArgumentOutOfRangeException(nameof(i))));
```

## Setters

Use `.Set(value)` after the keys. Delegates get the keys and the value.

```csharp
calculator.Setup(b => b
    .Indexer(0)
    .Set(Any<int>()));

calculator.Setup(b => b
    .Indexer(Any<int>())
    .Set(Any<int>())
    .Callback((i, value) => stored[i] = value));
```

## Several keys

An indexer with several keys takes them all:

```csharp
grid.Setup(b => b
    .Indexer(1, 2)
    .Returns("x"));
```

## Members named `Indexer`

The setup member for an indexer is a method named `Indexer`. If the mocked type also has a method named `Indexer`, both
become overloads of `b.Indexer(...)`:

- When the parameters are the same, as with `int Indexer(int i)` and `int this[int i]`, the generated code doesn't
  compile.
- When they differ, it compiles, but setups of the indexer aren't intercepted, so its matchers are paired by their
  placeholder values rather than by position.
