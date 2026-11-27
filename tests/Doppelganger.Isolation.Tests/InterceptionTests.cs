using Doppelganger.Isolation.Target;
using Simulacra.Isolation;

namespace Doppelganger.Isolation.Tests;

public class InterceptionTests
{
    [Fact]
    public void Replaces_a_non_virtual_method_called_from_production_code()
    {
        var calculator = new Calculator();
        var service = new InvoiceService(calculator);

        // Already JIT-compiled before the replacement: the profiler has to ReJIT it
        Assert.Equal(3, service.Total(1, 2));

        using (Interception.Replace(calculator, typeof(Calculator).GetMethod(nameof(Calculator.Add))!, _ => 42))
        {
            Assert.Equal(42, service.Total(1, 2));
            Assert.Equal(3, new InvoiceService(new Calculator()).Total(1, 2));
        }

        Assert.Equal(3, service.Total(1, 2));
    }

    [Fact]
    public void Replaces_a_method_not_compiled_yet()
    {
        var calculator = new Calculator();

        using (Interception.Replace(calculator, typeof(Calculator).GetMethod(nameof(Calculator.Describe))!, _ => "replaced"))
        {
            Assert.Equal("replaced", calculator.Describe(1));
        }

        Assert.Equal("Value 1", calculator.Describe(1));
    }

    [Fact]
    public void Replaces_a_void_method_and_passes_the_arguments()
    {
        var calculator = new Calculator();
        object?[]? arguments = null;

        using (Interception.Replace(calculator, typeof(Calculator).GetMethod(nameof(Calculator.Reset))!, _ => null))
        using (Interception.Replace(calculator, typeof(Calculator).GetMethod(nameof(Calculator.Add))!, args =>
        {
            arguments = args;
            return 0;
        }))
        {
            calculator.Reset();
            calculator.Add(5, 7);
        }

        Assert.Equal(0, calculator.Resets);
        Assert.Equal([5, 7], arguments!);
    }

    [Fact]
    public void Intercepts_a_generic_extension_method_for_one_first_argument()
    {
        IEnumerable<int> intercepted = [1, 2, 3];
        IEnumerable<int> other = [1, 2, 3];
        var any = new Func<IEnumerable<int>, bool>(Enumerable.Any).Method;

        using (Interception.InterceptFirstArgument(any, first => ReferenceEquals(first, intercepted), static (_, _) => false))
        {
            Assert.False(intercepted.Any());
            Assert.True(other.Any());
        }

        Assert.True(intercepted.Any());
    }

    [Fact]
    public void Intercepts_a_generic_extension_method_shared_by_reference_types_and_passes_calls_on()
    {
        List<string> intercepted = ["a"];
        var first = new Func<IEnumerable<string>, string>(Enumerable.First).Method;
        object?[]? arguments = null;

        using (Interception.InterceptFirstArgument(first, f => ReferenceEquals(f, intercepted), (args, next) =>
        {
            arguments = args;
            return "replaced " + next(args);
        }))
        {
            Assert.Equal("replaced a", intercepted.First());
            Assert.Equal("b", new List<string> { "b" }.First());
        }

        Assert.Same(intercepted, arguments![0]);
    }

    [Fact]
    public async Task Replacement_holds_across_await()
    {
        var calculator = new Calculator();

        using (Interception.Replace(calculator, typeof(Calculator).GetMethod(nameof(Calculator.Add))!, _ => -1))
        {
            await Task.Yield();
            var result = await Task.Run(() => new InvoiceService(calculator).Total(1, 2));

            Assert.Equal(-1, result);
        }
    }
}
