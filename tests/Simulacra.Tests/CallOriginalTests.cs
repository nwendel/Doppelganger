using Simulacra.Behaviors;
using Simulacra.Tests.Contracts;

namespace Simulacra.Tests;

/// <summary>
/// A class simulacrum's invocations can run the class's own implementation, through a base call the generator writes
/// for each override.
/// </summary>
public class CallOriginalTests
{
    private static readonly SimulacrumConstructor _constructor = new("M:Simulacra.Tests.Contracts.Account.#ctor", []);

    [Fact]
    public void CallOriginal_runs_the_base_implementation_of_every_kind_of_member()
    {
        var account = Simulacrum.Create<Account>(_constructor, new AnonymousBehavior(static (invocation, _) => invocation.CallOriginal(), static invocation => invocation.CanCallOriginal));

        account.Owner = "Ada";
        account[2] = 5;
        account.Changed += (_, _) => { };
        account.Close();

        Assert.Equal("Ada", account.Owner);
        Assert.Equal(20, account[2]);
        Assert.Equal(7m, account.Deposit(7m));
        Assert.Equal(["[2] = 5", "add", "closed"], account.Log);
    }

    [Fact]
    public void CallOriginal_returns_the_exception_the_original_throws()
    {
        var account = Simulacrum.Create<Account>(_constructor, new AnonymousBehavior(static (invocation, _) => invocation.CallOriginal()));

        Assert.Throws<ArgumentOutOfRangeException>(() => account.Deposit(-1m));
    }

    [Fact]
    public void Abstract_generic_and_interface_members_have_no_original()
    {
        var seen = new List<(string Name, bool CanCallOriginal)>();
        var behavior = new AnonymousBehavior((invocation, next) =>
        {
            seen.Add((invocation.Method.Name, invocation.CanCallOriginal));
            return next(invocation);
        });

        var account = Simulacrum.Create<Account>(_constructor, behavior, new DefaultValueBehavior());
        var calculator = Simulacrum.Create<ICalculator>(behavior, new DefaultValueBehavior());
        account.Balance();
        account.Echo(1);
        calculator.Add(1, 2);

        Assert.Equal([("Balance", false), ("Echo", false), ("Add", false)], seen);
        Assert.Throws<NotSupportedException>(() => Simulacrum.Create<ICalculator>(new AnonymousBehavior(static (invocation, _) => invocation.CallOriginal())).Add(1, 2));
    }
}
