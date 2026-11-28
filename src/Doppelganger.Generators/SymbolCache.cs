using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;

namespace Doppelganger.Generators;

// Caches values per distinct type, such as setup member models, across mentions and compilations.
// A value may only depend on the type, what its symbol leads to, the compilation's assembly (for [InternalsVisibleTo])
// and whether isolation is referenced. Two levels:
// - By symbol, with assembly identity and isolation, held weakly. Source types are new symbols every compilation;
// metadata types stay the same while the reference is unchanged.
// - Per compilation, by the annotated type, so constructed types such as IList<int> (new symbols each bind) are found
// again.
internal sealed class SymbolCache<TValue>
{
    private readonly ConditionalWeakTable<INamedTypeSymbol, Holder> _bySymbol = new();
    private readonly ConditionalWeakTable<Compilation, Scope> _byCompilation = new();

    public TValue Get(INamedTypeSymbol type, Compilation compilation, Func<INamedTypeSymbol, Compilation, TValue> create)
    {
        var scope = _byCompilation.GetValue(compilation, static c => new Scope(c));
        var holder = _bySymbol.GetValue(type, static _ => new Holder());
        if (holder.Entry is { } entry && entry.Context.Equals(scope.Context))
        {
            return entry.Value;
        }

        var value = scope.Values.GetOrAdd(type, t => create(t, compilation));
        holder.Entry = new Entry(scope.Context, value);
        return value;
    }

    // Everything of the compilation a value may depend on
    private sealed record Context(string Assembly, bool Isolated);

    private sealed record Entry(Context Context, TValue Value);

    private sealed class Holder
    {
        private volatile Entry? _entry;

        public Entry? Entry
        {
            get => _entry;
            set => _entry = value;
        }
    }

    private sealed class Scope(Compilation compilation)
    {
        public Context Context { get; } = new(compilation.Assembly.Identity.GetDisplayName(fullKey: true), SourceGeneration.Isolation.IsReferenced(compilation));

        public ConcurrentDictionary<INamedTypeSymbol, TValue> Values { get; } = new(SymbolEqualityComparer.IncludeNullability);
    }
}
