# Properties

Use `b.Property.Returns(...)` to set up a getter, and `b.Property.Set(...)` to set up a setter.

```csharp
calculator.Setup(b => b
    .Name
    .Returns("main"));

calculator.Setup(b => b
    .Name
    .Set(Any<string?>())
    .Callback(value => names.Add(value)));
```

## Getters

The getter takes the same responses as a method.

```csharp
calculator.Setup(b => b
    .Name
    .Returns("main"));

calculator.Setup(b => b
    .Name
    .ReturnsUsing(() => DateTime.Now.ToString()));

calculator.Setup(b => b
    .Name
    .Throws<InvalidOperationException>());
```

## Setters

The setter takes a value or a matcher, and the same responses as a void method. A setter setup is useful to allow
the setter on a strict mock, or to add a callback or an exception.

```csharp
// allows any value
calculator.Setup(b => b
    .Name
    .Set(Any<string?>()));

calculator.Setup(b => b
    .Name
    .Set("x")
    .Throws<ArgumentException>());

calculator.Setup(b => b
    .Name
    .Set(Any<string?>())
    .Callback(value => names.Add(value)));
```

## Without a setup

On a loose mock, a property remembers the last value it was set to:

```csharp
calculator.Instance.Name = "main";
Assert.Equal("main", calculator.Instance.Name);
```

A getter setup takes precedence. A setter setup that matches also takes precedence, so that value isn't remembered.
On a strict mock, both the getter and the setter throw.
