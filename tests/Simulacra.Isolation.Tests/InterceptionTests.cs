using System.Reflection;
using Doppelganger.Isolation.Target;

namespace Simulacra.Isolation.Tests;

public class InterceptionTests
{
    [Fact]
    public void Replace_NonVirtualMethod_ReplacesCallsFromProductionCode()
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
    public void Replace_MethodNotCompiledYet_Replaces()
    {
        var calculator = new Calculator();

        using (Interception.Replace(calculator, typeof(Calculator).GetMethod(nameof(Calculator.Describe))!, _ => "replaced"))
        {
            Assert.Equal("replaced", calculator.Describe(1));
        }

        Assert.Equal("Value 1", calculator.Describe(1));
    }

    [Fact]
    public void Replace_VoidMethod_PassesTheArguments()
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
    public void Intercept_GenericExtensionMethod_InterceptsForOneFirstArgument()
    {
        IEnumerable<int> intercepted = [1, 2, 3];
        IEnumerable<int> other = [1, 2, 3];
        var any = Interception.GetMethod(new Func<IEnumerable<int>, bool>(Enumerable.Any));

        using (Interception.InterceptFirstArgument(any, first => ReferenceEquals(first, intercepted), static (_, _, _, _) => false))
        {
            Assert.False(intercepted.Any());
            Assert.True(other.Any());
        }

        Assert.True(intercepted.Any());
    }

    [Fact]
    public void Intercept_SharedGenericExtensionMethod_PassesOtherCallsOn()
    {
        List<string> intercepted = ["a"];
        var first = Interception.GetMethod(new Func<IEnumerable<string>, string>(Enumerable.First));
        object?[]? arguments = null;

        using (Interception.InterceptFirstArgument(first, f => ReferenceEquals(f, intercepted), (_, _, args, next) =>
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
    public void Replace_ByReferenceParameters_PassesTheValuesAndAssignsRefAndOut()
    {
        var tryRate = typeof(ExchangeRates).GetMethod(nameof(ExchangeRates.TryRate))!;
        var round = typeof(ExchangeRates).GetMethod(nameof(ExchangeRates.Round))!;
        var fee = typeof(ExchangeRates).GetMethod(nameof(ExchangeRates.Fee))!;
        var amount = 2.346m;
        var unchanged = 10m;

        using (Interception.Replace(tryRate, (_, arguments) =>
        {
            arguments[1] = 11m;
            return (string?)arguments[0] == "SEK";
        }))
        using (Interception.Replace(round, (_, arguments) => arguments[0] = (decimal)arguments[0]! * 2))
        using (Interception.Replace(fee, (_, arguments) =>
        {
            var result = arguments[0];
            arguments[0] = -1m;
            return result;
        }))
        {
            Assert.True(ExchangeRates.TryRate("SEK", out var rate));
            Assert.Equal(11m, rate);
            ExchangeRates.Round(ref amount);
            Assert.Equal(4.692m, amount);

            // An in argument isn't assigned
            Assert.Equal(10m, ExchangeRates.Fee(in unchanged));
            Assert.Equal(10m, unchanged);
        }

        ExchangeRates.Round(ref amount);
        Assert.Equal(4.69m, amount);
    }

    [Fact]
    public void Intercept_MemberOfGenericType_HandlesOnlyThatInstantiation()
    {
        var get = typeof(ItemCache<string>).GetMethod(nameof(ItemCache<string>.Get))!;
        MethodInfo? called = null;

        using (Interception.Intercept(get, (method, _, _, _) =>
        {
            called = method;
            return "replaced";
        }))
        {
            Assert.Equal("replaced", new ItemCache<string>("names").Get("a"));
            Assert.Throws<InvalidOperationException>(() => new ItemCache<object>("objects").Get("a"));
            Assert.Throws<InvalidOperationException>(() => new ItemCache<int>("numbers").Get("a"));
        }

        Assert.Equal(get, called);
        Assert.Throws<InvalidOperationException>(() => new ItemCache<string>("names").Get("a"));
    }

    [Fact]
    public async Task Replace_AcrossAwait_Holds()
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
