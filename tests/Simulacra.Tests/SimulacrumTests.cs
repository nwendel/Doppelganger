using System.Diagnostics.CodeAnalysis;
using Simulacra.Behaviors;
using Simulacra.Tests.Contracts;

namespace Simulacra.Tests;

public class SimulacrumTests
{
    private static readonly string[] _repositoryItems = ["a", "b"];

    [Fact]
    public void Create_Interface_ImplementsInterfaceAndISimulacrum()
    {
        var calculator = Simulacrum.Create<ICalculator>();

        Assert.IsAssignableFrom<ICalculator>(calculator);
        Assert.IsAssignableFrom<ISimulacrum>(calculator);
    }

    [Fact]
    public void Create_NoBehaviors_ThrowsNotImplemented()
    {
        var calculator = Simulacrum.Create<ICalculator>();

        var exception = Assert.Throws<NotImplementedException>(() => calculator.Add(1, 2));
        Assert.Contains("Add", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Create_UngeneratedInterfaceSet_ThrowsSimulacrumException()
    {
        Assert.Throws<SimulacrumException>(() => Simulacrum.Create([typeof(IUnused)], []));
    }

    [Fact]
    public void Invoke_Method_PassesMethodAndArgumentsToBehavior()
    {
        IMethodInvocation? seen = null;
        var calculator = Simulacrum.Create<ICalculator>(new AnonymousBehavior((invocation, next) =>
        {
            seen = invocation;
            return invocation.CreateValueReturn(42);
        }));

        var result = calculator.Add(1, 2);

        Assert.Equal(42, result);
        Assert.NotNull(seen);
        Assert.Same(calculator, seen.Target);
        Assert.Equal(typeof(ICalculator).GetMethod(nameof(ICalculator.Add), [typeof(int), typeof(int)]), seen.Method);
        Assert.Equal([1, 2], seen.Arguments);
    }

    [Fact]
    public void Invoke_Overloads_ReportDistinctMethods()
    {
        var methods = new List<string>();
        var calculator = Simulacrum.Create<ICalculator>(new AnonymousBehavior((invocation, next) =>
        {
            methods.Add($"{invocation.Method.Name}/{invocation.Method.GetParameters().Length}");
            return invocation.CreateValueReturn(0);
        }));

        calculator.Add(1, 2);
        calculator.Add(1, 2, 3);

        Assert.Equal(["Add/2", "Add/3"], methods);
    }

    [Fact]
    public void Invoke_Pipeline_RunsBehaviorsInOrderAndSkipsThoseThatDoNotApply()
    {
        var order = new List<string>();
        var calculator = Simulacrum.Create<ICalculator>(
            new AnonymousBehavior((invocation, next) =>
            {
                order.Add("first");
                return next(invocation);
            }),
            new AnonymousBehavior(
                (invocation, next) =>
                {
                    order.Add("skipped");
                    return next(invocation);
                },
                static _ => false),
            new AnonymousBehavior((invocation, next) =>
            {
                order.Add("last");
                return invocation.CreateValueReturn(7);
            }));

        Assert.Equal(7, calculator.Add(1, 2));
        Assert.Equal(["first", "last"], order);
    }

    [Fact]
    public void Invoke_ExceptionReturn_ThrowsToCaller()
    {
        var calculator = Simulacrum.Create<ICalculator>(new AnonymousBehavior(static (invocation, next) =>
            invocation.CreateExceptionReturn(new InvalidOperationException("boom"))));

        var exception = Assert.Throws<InvalidOperationException>(() => calculator.TurnOn());
        Assert.Equal("boom", exception.Message);
    }

    [Fact]
    public void Invoke_RefAndOutParameters_AreAssignedFromReturn()
    {
        var calculator = Simulacrum.Create<ICalculator>(new AnonymousBehavior(static (invocation, next) =>
        {
            var x = (int)invocation.Arguments[0]!;
            var y = (int)invocation.Arguments[1]!;
            return invocation.CreateValueReturn(true, [x * 10, y * 10, x + y]);
        }));

        var x = 1;
        var y = 2;
        var result = calculator.TryAdd(ref x, ref y, out var z);

        Assert.True(result);
        Assert.Equal(10, x);
        Assert.Equal(20, y);
        Assert.Equal(3, z);
    }

    [Fact]
    public void Invoke_OutParameters_PassTheCallersValue()
    {
        object? seen = null;
        var calculator = Simulacrum.Create<ICalculator>(new AnonymousBehavior((invocation, next) =>
        {
            seen = invocation.Arguments[2];
            return invocation.CreateValueReturn(true);
        }));

        var x = 1;
        var y = 2;
        int? z = 42;
        calculator.TryAdd(ref x, ref y, out z);

        Assert.Equal(42, seen);
        Assert.Equal(42, z);
    }

    [Fact]
    public void Invoke_PropertiesIndexersAndEvents_ReportAccessorMethods()
    {
        var methods = new List<string>();
        var calculator = Simulacrum.Create<ICalculator>(
            new AnonymousBehavior((invocation, next) =>
            {
                methods.Add(invocation.Method.Name);
                return next(invocation);
            }),
            new DefaultValueBehavior());

        _ = calculator.IsOn;
        calculator.Mode = CalculatorMode.Scientific;
        _ = calculator.Mode;
        calculator["a"] = 1;
        _ = calculator["a"];
        calculator.TurnedOn += static (_, _) => { };
        calculator.TurnedOn -= static (_, _) => { };

        Assert.Equal(["get_IsOn", "set_Mode", "get_Mode", "set_Item", "get_Item", "add_TurnedOn", "remove_TurnedOn"], methods);
    }

    [Fact]
    public async Task DefaultValueBehavior_ReturnsEmptyCollections()
    {
        var collections = Simulacrum.Create<ICollections>(new DefaultValueBehavior());

        Assert.Empty(collections.Array());
        Assert.Empty(collections.Enumerable());
        Assert.Empty(collections.Collection());
        Assert.Empty(collections.List());
        Assert.Empty(collections.ReadOnlyCollection());
        Assert.Empty(collections.ReadOnlyList());
        Assert.Empty(collections.Set());
        Assert.Empty(collections.ReadOnlySet());
        Assert.Empty(collections.Dictionary());
        Assert.Empty(collections.ReadOnlyDictionary());
        Assert.Empty(collections.NonGenericEnumerable());
        Assert.Empty(collections.NonGenericCollection());
        Assert.Empty(collections.NonGenericList());
        Assert.Empty(collections.ConcreteList());
        Assert.Empty(collections.ConcreteDictionary());
        Assert.Empty(collections.ConcreteSet());
        Assert.Empty(await collections.ReadListAsync());
        Assert.Empty(await collections.EnumerableValueAsync());
        await collections.CompletedValueAsync();
        Assert.Equal(0, await collections.NumberValueAsync());
        Assert.True(collections.TryGetList(out var list) is false && list.Count == 0);
        Assert.Null(collections.Text());

        var count = 0;
        await foreach (var unused in collections.AsyncEnumerable())
        {
            count++;
        }

        Assert.Equal(0, count);
    }

    [Fact]
    public void Create_Delegate_RoutesInvokeThroughThePipeline()
    {
        IMethodInvocation? seen = null;
        var format = Simulacrum.Create<Func<int, string>>(new AnonymousBehavior((invocation, next) =>
        {
            seen = invocation;
            return invocation.CreateValueReturn($"#{invocation.Arguments[0]}");
        }));

        Assert.Equal("#5", format(5));
        Assert.Equal(typeof(Func<int, string>).GetMethod("Invoke"), seen!.Method);
        Assert.IsAssignableFrom<ISimulacrum>(format.Target);
    }

    [Fact]
    public void DefaultValueBehavior_ReturnsFreshMutableCollections()
    {
        var collections = Simulacrum.Create<ICollections>(new DefaultValueBehavior());

        collections.List().Add(1);
        collections.ConcreteList().Add(1);

        Assert.Empty(collections.List());
        Assert.Empty(collections.ConcreteList());
        Assert.NotSame(collections.Dictionary(), collections.Dictionary());
    }

    [Fact]
    public void DefaultValueBehavior_ReturnsDefaults()
    {
        var calculator = Simulacrum.Create<ICalculator>(new DefaultValueBehavior());

        Assert.Equal(0, calculator.Add(1, 2));
        Assert.Null(calculator.Recall("x"));
        Assert.Equal(CalculatorMode.Standard, calculator.Mode);
        var x = 1;
        var y = 2;
        Assert.False(calculator.TryAdd(ref x, ref y, out var z));
        Assert.Null(z);
    }

    [Fact]
    public async Task DefaultValueBehavior_ReturnsCompletedTasks()
    {
        var repository = Simulacrum.Create<IRepository<string>>(new DefaultValueBehavior());

        await repository.SaveAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(0, await repository.CountAsync());
        Assert.Null(await repository.FindAsync(1));
    }

    [Fact]
    public void Invoke_GenericMethod_ReportsClosedMethod()
    {
        MethodInfoCapture capture = new();
        var simulacrum = Simulacrum.Create<IGenericMethods>(capture, new DefaultValueBehavior());

        simulacrum.Echo(5);
        Assert.Equal(typeof(int), capture.Method!.GetGenericArguments().Single());

        simulacrum.Convert<string, List<int>>("x");
        Assert.Equal([typeof(string), typeof(List<int>)], capture.Method!.GetGenericArguments());

        simulacrum.Process<string>([], [], []);
        Assert.Equal("Process", capture.Method!.Name);
    }

    [Fact]
    public void Invoke_InheritedGenericInterface_HandlesBaseMembers()
    {
        var repository = Simulacrum.Create<IRepository<string>>(new AnonymousBehavior(static (invocation, next) =>
            invocation.CreateValueReturn(invocation.Method.Name == "get_All" ? _repositoryItems : "item")));

        Assert.Equal("item", repository.Get(1));
        Assert.Equal(["a", "b"], repository.All);
    }

    [Fact]
    public void Create_MultipleInterfaces_ImplementsAll()
    {
        var simulacrum = Simulacrum.Create<IFirst, ISecond>(new AnonymousBehavior(static (invocation, next) =>
            invocation.CreateValueReturn(invocation.Method.DeclaringType == typeof(IFirst) ? 1 : "two")));

        Assert.Equal(1, simulacrum.Get());
        Assert.Equal(1, simulacrum.Value);
        Assert.Equal("two", ((ISecond)simulacrum).Get());
        Assert.Equal("two", ((ISecond)simulacrum).Value);
    }

    [Fact]
    public void Create_InterfaceSetInAnyOrder_ResolvesSameSimulacrum()
    {
        var first = Simulacrum.Create<IFirst, ISecond>();
        var second = Simulacrum.Create<ISecond, IFirst>();

        Assert.Equal(first.GetType(), second.GetType());
    }

    [Fact]
    [SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The test omits the optional parameter on purpose")]
    public void Invoke_EdgeCases_Compile()
    {
        var simulacrum = Simulacrum.Create<IDisposableEdgeCases>(new DefaultValueBehavior());

        simulacrum.Keywords(1, "e", new object());
        var value = 1;
        simulacrum.Modifiers(in value, in value, 1, 2, 3);
        Assert.Equal((0, null), simulacrum.Tuple(("a", 1)));
        Assert.Null(simulacrum.Dynamic(1, []));
        Assert.Equal("default", simulacrum.DefaultImplementation());
        Assert.Equal(0, simulacrum.Optional("a"));
        simulacrum.Dispose();
    }

    [Fact]
    public void Implementation_KeepsParamsAndDefaultValues()
    {
        var type = Simulacrum.Create<IEdgeCases>().GetType();
        var methods = type.GetMethods(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

        var modifiers = methods.Single(static m => m.Name.EndsWith(".Modifiers", StringComparison.Ordinal)).GetParameters();
        Assert.True(modifiers[^1].IsDefined(typeof(ParamArrayAttribute), inherit: false));

        var optional = methods.Single(static m => m.Name.EndsWith(".Optional", StringComparison.Ordinal)).GetParameters();
        Assert.False(optional[0].HasDefaultValue);
        Assert.Equal(3, optional[1].DefaultValue);
        Assert.True(optional[2].HasDefaultValue);
    }

    [Fact]
    public void Of_CustomFactory_GeneratesSimulacrumForCallSite()
    {
        var calculator = Stub.Of<ICalculator>();

        Assert.Equal(0, calculator.Add(1, 2));
    }

    [Fact]
    public void AddBehavior_Lambda_AddsToPipeline()
    {
        var calculator = Simulacrum.Create<ICalculator>()
            .AddBehavior(static (invocation, next) => invocation.CreateValueReturn(3));

        Assert.Equal(3, calculator.Add(1, 2));
    }

    [Fact]
    public void RecordingBehavior_RecordsInvocations()
    {
        var recorder = new RecordingBehavior();
        var calculator = Simulacrum.Create<ICalculator>(recorder, new DefaultValueBehavior());

        calculator.Store("a", 1);
        calculator.Recall("a");

        Assert.Equal(["Store", "Recall"], recorder.Invocations.Select(static i => i.Invocation.Method.Name));
    }

    private sealed class MethodInfoCapture : ISimulacrumBehavior
    {
        public System.Reflection.MethodInfo? Method { get; private set; }

        public bool AppliesTo(IMethodInvocation invocation) => true;

        public IMethodReturn Execute(IMethodInvocation invocation, ExecuteNext next)
        {
            Method = invocation.Method;
            return next(invocation);
        }
    }
}
