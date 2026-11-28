using Doppelganger.Isolation.Target;
using Simulacra.Isolation;

namespace Doppelganger.Isolation.Tests;

public class StaticAndConstructorTests
{
    private static readonly DateTime _fixedNow = new(2026, 11, 4, 9, 0, 0, DateTimeKind.Local);

    [Fact]
    public void Replace_DateTimeNow_ReplacesCallsFromProductionCode()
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
    public async Task Replace_Static_FlowsWithTheTestButNotToOtherWork()
    {
        var service = new InvoiceService(new Calculator());
        var now = typeof(DateTime).GetProperty(nameof(DateTime.Now))!.GetMethod!;

        using (Interception.Replace(now, (_, _) => _fixedNow))
        {
            await Task.Yield();
            Assert.Equal(_fixedNow, await Task.Run(service.Stamp));

            // Work that doesn't flow the test's ExecutionContext (e.g. a parallel test) sees the real clock
            var outside = new TaskCompletionSource<DateTime>();
            ThreadPool.UnsafeQueueUserWorkItem(_ => outside.SetResult(service.Stamp()), null);
            Assert.NotEqual(_fixedNow, await outside.Task.ConfigureAwait(true));
        }
    }

    [Fact]
    public void Replace_Constructor_ReplacesNewInProductionCode()
    {
        var service = new InvoiceService(new Calculator());
        var constructor = typeof(Mailer).GetConstructor([typeof(string)])!;
        var send = typeof(Mailer).GetMethod(nameof(Mailer.Send))!;
        var hosts = new List<object?>();
        var sent = new List<object?[]>();

        // Runs instead of the constructor body on the uninitialized object and replaces its methods, so the code under
        // test talks to a fake it created itself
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
