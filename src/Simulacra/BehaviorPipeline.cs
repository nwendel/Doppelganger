using System.Collections.ObjectModel;

namespace Simulacra;

/// <summary>
/// Runs an invocation through a list of behaviors, chain of responsibility style.
/// </summary>
public sealed class BehaviorPipeline
{
    private readonly BehaviorList _behaviors;

    public BehaviorPipeline(IEnumerable<ISimulacrumBehavior> behaviors)
    {
        ArgumentNullException.ThrowIfNull(behaviors);
        _behaviors = new BehaviorList([.. behaviors]);
    }

    public IList<ISimulacrumBehavior> Behaviors => _behaviors;

    /// <summary>
    /// Runs the invocation and returns its result. When no behavior handles it, the result carries a
    /// <see cref="NotImplementedException"/>.
    /// </summary>
    public IMethodReturn Invoke(IMethodInvocation invocation)
    {
        ArgumentNullException.ThrowIfNull(invocation);
        return _behaviors.GetChain().Start(invocation);
    }

    /// <summary>
    /// Runs the invocation and throws if its result carries an exception.
    /// </summary>
    public IMethodReturn Execute(IMethodInvocation invocation)
        => Invoke(invocation).ThrowIfException();

    // Behaviors can change the list for later calls; a call runs on the chain of the list as it was when it started
    private sealed class BehaviorList(IList<ISimulacrumBehavior> list) : Collection<ISimulacrumBehavior>(list)
    {
        private int _version;
        private Chain? _chain;

        public Chain GetChain()
        {
            var version = Volatile.Read(ref _version);
            var chain = _chain;
            if (chain is null || chain.Version != version)
            {
                chain = new Chain(version, [.. Items]);
                _chain = chain;
            }

            return chain;
        }

        protected override void InsertItem(int index, ISimulacrumBehavior item)
        {
            base.InsertItem(index, item);
            Interlocked.Increment(ref _version);
        }

        protected override void SetItem(int index, ISimulacrumBehavior item)
        {
            base.SetItem(index, item);
            Interlocked.Increment(ref _version);
        }

        protected override void RemoveItem(int index)
        {
            base.RemoveItem(index);
            Interlocked.Increment(ref _version);
        }

        protected override void ClearItems()
        {
            base.ClearItems();
            Interlocked.Increment(ref _version);
        }
    }

    // The next delegate behind each behavior, made once rather than on every call
    private sealed class Chain
    {
        private readonly ISimulacrumBehavior[] _behaviors;
        private readonly ExecuteNext[] _next;

        public Chain(int version, ISimulacrumBehavior[] behaviors)
        {
            Version = version;
            _behaviors = behaviors;
            _next = new ExecuteNext[behaviors.Length + 1];
            for (var i = 0; i < _next.Length; i++)
            {
                var start = i;
                _next[i] = invocation => Run(start, invocation);
            }
        }

        public int Version { get; }

        public IMethodReturn Start(IMethodInvocation invocation) => Run(0, invocation);

        private IMethodReturn Run(int start, IMethodInvocation invocation)
        {
            for (var i = start; i < _behaviors.Length; i++)
            {
                if (_behaviors[i].AppliesTo(invocation))
                {
                    return _behaviors[i].Execute(invocation, _next[i + 1]);
                }
            }

            return invocation.CreateExceptionReturn(new NotImplementedException($"No behavior handled {invocation}"));
        }
    }
}
