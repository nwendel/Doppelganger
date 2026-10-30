using Mimics.Behaviors;
using Mimics.Tests.Contracts;

namespace Mimics.Tests;

public class MimicTests
{
    private static readonly string[] _repositoryItems = ["a", "b"];

    [Fact]
    public void Create_Interface_ImplementsInterfaceAndIMimic()
    {
        var calculator = Mimic.Create<ICalculator>();

        Assert.IsAssignableFrom<ICalculator>(calculator);
        Assert.IsAssignableFrom<IMimic>(calculator);
    }

    [Fact]
    public void Create_NoBehaviors_ThrowsNotImplemented()
    {
        var calculator = Mimic.Create<ICalculator>();

        var exception = Assert.Throws<NotImplementedException>(() => calculator.Add(1, 2));
        Assert.Contains("Add", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Create_UngeneratedInterfaceSet_ThrowsMimicException()
    {
        Assert.Throws<MimicException>(() => Mimic.Create([typeof(IUnused)], []));
    }

    [Fact]
    public void Invoke_Method_PassesMethodAndArgumentsToBehavior()
    {
        IMethodInvocation? seen = null;
        var calculator = Mimic.Create<ICalculator>(new AnonymousBehavior((invocation, next) =>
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
        var calculator = Mimic.Create<ICalculator>(new AnonymousBehavior((invocation, next) =>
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
        var calculator = Mimic.Create<ICalculator>(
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
        var calculator = Mimic.Create<ICalculator>(new AnonymousBehavior(static (invocation, next) =>
            invocation.CreateExceptionReturn(new InvalidOperationException("boom"))));

        var exception = Assert.Throws<InvalidOperationException>(() => calculator.TurnOn());
        Assert.Equal("boom", exception.Message);
    }

    [Fact]
    public void Invoke_RefAndOutParameters_AreAssignedFromReturn()
    {
        var calculator = Mimic.Create<ICalculator>(new AnonymousBehavior(static (invocation, next) =>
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
        var calculator = Mimic.Create<ICalculator>(new AnonymousBehavior((invocation, next) =>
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
        var calculator = Mimic.Create<ICalculator>(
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
    public void DefaultValueBehavior_ReturnsDefaults()
    {
        var calculator = Mimic.Create<ICalculator>(new DefaultValueBehavior());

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
        var repository = Mimic.Create<IRepository<string>>(new DefaultValueBehavior());

        await repository.SaveAsync();
        Assert.Equal(0, await repository.CountAsync());
        Assert.Null(await repository.FindAsync(1));
    }

    [Fact]
    public void Invoke_GenericMethod_ReportsClosedMethod()
    {
        MethodInfoCapture capture = new();
        var mimic = Mimic.Create<IGenericMethods>(capture, new DefaultValueBehavior());

        mimic.Echo(5);
        Assert.Equal(typeof(int), capture.Method!.GetGenericArguments().Single());

        mimic.Convert<string, List<int>>("x");
        Assert.Equal([typeof(string), typeof(List<int>)], capture.Method!.GetGenericArguments());

        mimic.Process<string>([], [], []);
        Assert.Equal("Process", capture.Method!.Name);
    }

    [Fact]
    public void Invoke_InheritedGenericInterface_HandlesBaseMembers()
    {
        var repository = Mimic.Create<IRepository<string>>(new AnonymousBehavior(static (invocation, next) =>
            invocation.CreateValueReturn(invocation.Method.Name == "get_All" ? _repositoryItems : "item")));

        Assert.Equal("item", repository.Get(1));
        Assert.Equal(["a", "b"], repository.All);
    }

    [Fact]
    public void Create_MultipleInterfaces_ImplementsAll()
    {
        var mimic = Mimic.Create<IFirst, ISecond>(new AnonymousBehavior(static (invocation, next) =>
            invocation.CreateValueReturn(invocation.Method.DeclaringType == typeof(IFirst) ? 1 : "two")));

        Assert.Equal(1, mimic.Get());
        Assert.Equal(1, mimic.Value);
        Assert.Equal("two", ((ISecond)mimic).Get());
        Assert.Equal("two", ((ISecond)mimic).Value);
    }

    [Fact]
    public void Create_InterfaceSetInAnyOrder_ResolvesSameMimic()
    {
        var first = Mimic.Create<IFirst, ISecond>();
        var second = Mimic.Create<ISecond, IFirst>();

        Assert.Equal(first.GetType(), second.GetType());
    }

    [Fact]
    public void Invoke_EdgeCases_Compile()
    {
        var mimic = Mimic.Create<IDisposableEdgeCases>(new DefaultValueBehavior());

        mimic.Keywords(1, "e", new object());
        var value = 1;
        mimic.Modifiers(in value, in value, 1, 2, 3);
        Assert.Equal((0, null), mimic.Tuple(("a", 1)));
        Assert.Null(mimic.Dynamic(1, []));
        Assert.Equal("default", mimic.DefaultImplementation());
        mimic.Dispose();
    }

    [Fact]
    public void Of_CustomFactory_GeneratesMimicForCallSite()
    {
        var calculator = Stub.Of<ICalculator>();

        Assert.Equal(0, calculator.Add(1, 2));
    }

    [Fact]
    public void AddBehavior_Lambda_AddsToPipeline()
    {
        var calculator = Mimic.Create<ICalculator>()
            .AddBehavior(static (invocation, next) => invocation.CreateValueReturn(3));

        Assert.Equal(3, calculator.Add(1, 2));
    }

    [Fact]
    public void RecordingBehavior_RecordsInvocations()
    {
        var recorder = new RecordingBehavior();
        var calculator = Mimic.Create<ICalculator>(recorder, new DefaultValueBehavior());

        calculator.Store("a", 1);
        calculator.Recall("a");

        Assert.Equal(["Store", "Recall"], recorder.Invocations.Select(static i => i.Invocation.Method.Name));
    }

    private sealed class MethodInfoCapture : IMimicBehavior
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
