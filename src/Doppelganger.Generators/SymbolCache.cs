using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;

namespace Doppelganger.Generators;

/// <summary>
/// Values worked out from a type, such as the model of its setup members, kept so that each is worked out once per
/// distinct type, not once for every mention of it, and not again for the next compilation while the type is the same.
/// </summary>
/// <remarks>
/// <para>
/// A value may depend on the type, everything the type's symbol leads to, and two things of the compilation: its
/// assembly, which decides what is accessible, such as internals given with [InternalsVisibleTo], and whether the
/// isolation package is referenced. Nothing else of the compilation may go into it. A value may hold symbols the type
/// leads to, such as its members, which it then keeps no longer than the type itself. Values are kept two ways:
/// </para>
/// <list type="bullet">
/// <item>By the type's symbol, together with the assembly identity and isolation they were worked out for, and used
/// only for a compilation with the same. A type declared in source is a new symbol in every compilation, so its value is
/// worked out again whenever the project changes, and never outlives the compilation. A type of a metadata reference is
/// the same symbol for as long as that reference, and those it depends on, are unchanged; when one changes, the symbols
/// are new. Symbols are held weakly.</item>
/// <item>For one compilation, by the type with its nullable annotations, tuple names and the like, which finds the
/// value again for a constructed type such as <c>IList&lt;int&gt;</c>, a new symbol every time it is bound.</item>
/// </list>
/// </remarks>
internal sealed class SymbolCache<TValue>
{
    private readonly ConditionalWeakTable<INamedTypeSymbol, Holder> _bySymbol = new();
    private readonly ConditionalWeakTable<Compilation, Scope> _byCompilation = new();

    /// <summary>
    /// The value for <paramref name="type"/> in <paramref name="compilation"/>, worked out with
    /// <paramref name="create"/> when there is none for it yet.
    /// </summary>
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

    // What of the compilation a value may depend on: the identity of its assembly, which is what [InternalsVisibleTo]
    // grants access to, and whether the isolation package is referenced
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
