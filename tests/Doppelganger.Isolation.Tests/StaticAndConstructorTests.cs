using Doppelganger.Isolation.Target;
using Simulacra.Isolation;

namespace Doppelganger.Isolation.Tests;

public class StaticAndConstructorTests
{
    private static readonly DateTime _fixedNow = new(2026, 11, 4, 9, 0, 0, DateTimeKind.Local);

    [Fact]
    public void Replaces_DateTime_Now_called_from_production_code()
    {
        var service = new InvoiceService(new Calculator());
        var now = typeof(DateTime).GetProperty(nameof(DateTime.Now))!.GetMethod!;

        using (Interception.Replace(now, (_, _) => _fixedNow))
        {
            Assert.Equal(_fixedNow, service.Stamp());
        }

        Assert.NotEqual(_fixedNow, service.Stamp());
    }

    [Fact]
    public async Task Replaced_static_flows_with_the_test_but_not_to_other_work()
    {
        var service = new InvoiceService(new Calculator());
        var now = typeof(DateTime).GetProperty(nameof(DateTime.Now))!.GetMethod!;

        using (Interception.Replace(now, (_, _) => _fixedNow))
        {
            await Task.Yield();
            Assert.Equal(_fixedNow, await Task.Run(service.Stamp));

            // Work that doesn't flow the test's ExecutionContext, like another test running in parallel, sees the
            // real clock
            var outside = new TaskCompletionSource<DateTime>();
            ThreadPool.UnsafeQueueUserWorkItem(_ => outside.SetResult(service.Stamp()), null);
            Assert.NotEqual(_fixedNow, await outside.Task.ConfigureAwait(true));
        }
    }

    [Fact]
    public void Replaces_a_constructor_called_with_new_in_production_code()
    {
        var service = new InvoiceService(new Calculator());
        var constructor = typeof(Mailer).GetConstructor([typeof(string)])!;
        var send = typeof(Mailer).GetMethod(nameof(Mailer.Send))!;
        var hosts = new List<object?>();
        var sent = new List<object?[]>();

        // The replacement runs instead of the constructor body, gets the new (uninitialized) object, and replaces
        // its methods: the code under test talks to a fake it created itself
        using (Interception.Replace(constructor, (mailer, arguments) =>
        {
            hosts.Add(arguments[0]);
            Interception.Replace(mailer!, send, sendArguments =>
            {
                sent.Add(sendArguments);
                return null;
            });
            return null;
        }))
        using (Interception.Replace(typeof(DateTime).GetProperty(nameof(DateTime.Now))!.GetMethod!, (_, _) => _fixedNow))
        {
            service.Send("customer@example.com");
        }

        Assert.Equal(["smtp.example.com"], hosts);
        Assert.Equal(["customer@example.com", "Invoice 2026-11-04"], Assert.Single(sent));
        Assert.Throws<InvalidOperationException>(() => service.Send("customer@example.com"));
    }
}
