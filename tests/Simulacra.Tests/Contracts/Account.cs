namespace Simulacra.Tests.Contracts;

/// <summary>
/// A class with virtual members of every kind, whose own implementations a behavior can call through CallOriginal.
/// </summary>
public abstract class Account
{
    private readonly List<string> _log = [];

    public IReadOnlyList<string> Log => _log;

    public virtual string? Owner { get; set; }

    public virtual int this[int index]
    {
        get => index * 10;
        set => _log.Add($"[{index}] = {value}");
    }

    public virtual event EventHandler? Changed
    {
        add => _log.Add("add");
        remove => _log.Add("remove");
    }

    public virtual decimal Deposit(decimal amount) => amount > 0 ? amount : throw new ArgumentOutOfRangeException(nameof(amount));

    public virtual void Close() => _log.Add("closed");

    public virtual T Echo<T>(T value) => value;

    public abstract decimal Balance();
}
