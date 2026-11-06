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
