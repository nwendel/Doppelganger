using Microsoft.CodeAnalysis;

namespace Doppelganger.Generators.Tests;

public class MockMembersGeneratorTests
{
    // The mock classes of every static class the references have depend on the SDK and are too many to keep as a
    // snapshot; the runner still checks that they compile
    private static SettingsTask VerifyIsolated(GeneratorDriver driver)
        => Verify(driver).IgnoreGeneratedResult(static r => r.HintName == MockMembersGenerator.ReferencedStaticClassMocksHintName);

    [Fact]
    public Task No_mocks_generate_nothing()
        => Verify(GeneratorRunner.Run("""
            namespace Tests;

            public interface IService
            {
                void Run();
            }
            """));

    [Fact]
    public Task Static_mocks_get_setup_members_for_the_type_s_statics()
        => VerifyIsolated(GeneratorRunner.RunIsolated("""
            using System;
            using System.Threading.Tasks;
            using Doppelganger;
            using static Doppelganger.Arguments;

            namespace Tests;

            public class Rates
            {
                public static decimal Rate(string currency) => 0;
                public static decimal Rate(string from, string to) => 0;
                public static Task<decimal> RateAsync(string currency) => Task.FromResult(0m);
                public static Task FlushAsync() => Task.CompletedTask;
                public static void Log(string message, params object[] values) { }
                public static string Currency { get; set; } = "EUR";
                public static int Version => 1;
                public static int Counter { set { } }
                public static string Init { get; } = "";
                internal static int Internal() => 0;

                // None of these get a setup member
                public int Instance() => 0;
                public static T Generic<T>() => default!;
                public static void ByRef(ref int value) { }
                public static bool TryParse(string text, out int value) { value = 0; return false; }
                public static int Span(ReadOnlySpan<char> text) => 0;
                protected static int Protected() => 0;
                private static int Private() => 0;
                [Obsolete("Gone", true)] public static int Gone() => 0;
                public static Rates operator +(Rates a, Rates b) => a;
                public static readonly int Field = 1;
            }

            public static class Usage
            {
                public static void Run()
                {
                    using var rates = new StaticMock<Rates>();
                    rates.Setup(s => s.Rate(Any<string>(), "EUR").Returns(2m));
                    rates.Setup(s => s.Currency.Returns("SEK"));
                    rates.Verify(s => s.Log("a", 1, Any<object>()), Times.Once);
                }
            }
            """));

    [Fact]
    public Task Static_classes_get_a_mock_class_in_their_namespace_and_setup_members_when_used()
    {
        // The static classes are the code under test's, in a referenced library: the project's own get no mock class
        var library = GeneratorRunner.CompileLibrary("""
            using System.Threading.Tasks;

            public static class GlobalSettings
            {
                public static int Level => 1;
            }

            namespace Tests
            {
                public static class Settings
                {
                    public static int Retries { get; set; }
                    public static string Load(string key) => key;
                    public static Task<string> LoadAsync(string key) => Task.FromResult(key);
                    public static void Log(string message, params object[] values) { }
                    public static string Shout(this string text, int times) => text;
                    public static T Generic<T>() => default!;
                    public static void ByRef(ref int value) { }
                }
            }

            // Same name, other namespace: its own mock class, without setup members as nothing uses it
            namespace Tests.Other
            {
                public static class Settings
                {
                    public static int Version => 1;
                }
            }
            """);

        var driver = GeneratorRunner.RunIsolated(
            """
            using Doppelganger;
            using static Doppelganger.Arguments;

            namespace Tests
            {
                public class Usage
                {
                    public void Run()
                    {
                        using var settings = new SettingsStaticMock();
                        settings.Setup(s => s.Load(Any<string>()).ReturnsUsing(key => key + "!"));
                        settings.Setup(s => s.Retries.Returns(3));
                        settings.Setup(s => s.Shout(Any<string>(), 2).Returns("A"));
                        settings.Verify(s => s.Log("a", 1, Any<object>()), Times.Once);

                        using var global = new GlobalSettingsStaticMock();
                        global.Setup(s => s.Level.Returns(2));
                    }
                }
            }
            """,
            out var output,
            library);

        // The shells are in the ignored source with those of the framework, each in its class's namespace
        Assert.All(
            ["Tests.SettingsStaticMock", "Tests.Other.SettingsStaticMock", "GlobalSettingsStaticMock"],
            name => Assert.Equal("Doppelganger.StaticClassMock<TMembers>", output.GetTypeByMetadataName(name)?.BaseType?.OriginalDefinition.ToDisplayString()));

        return VerifyIsolated(driver);
    }

    [Fact]
    public Task Mocked_extension_methods()
        => VerifyIsolated(GeneratorRunner.RunIsolated("""
            using System.Collections;
            using System.Collections.Generic;
            using System.Threading.Tasks;
            using Doppelganger;
            using static Doppelganger.Arguments;

            [assembly: MockExtensions(typeof(Tests.SequenceExtensions))]
            [assembly: MockExtensions(typeof(Tests.ShapeExtensions))]

            namespace Tests
            {
                public interface IShape
                {
                    string Name { get; }

                    string Describe(int width);
                }

                public interface IBag<T> : IEnumerable<T>
                {
                    int Count { get; }
                }

                public static class SequenceExtensions
                {
                    // TSource comes from the receiver: IsEmpty() on every IEnumerable<int>, through IBag<int>
                    public static bool IsEmpty<TSource>(this IEnumerable<TSource> source) => true;
                    public static TSource FirstOr<TSource>(this IEnumerable<TSource> source, TSource fallback) => fallback;
                    public static Task<int> CountAsync<TSource>(this IEnumerable<TSource> source) => Task.FromResult(0);
                    public static void Clear<TSource>(this IEnumerable<TSource> source) { }

                    // Left out: IBag<int>.Count would be ambiguous with it
                    public static int Count<TSource>(this IEnumerable<TSource> source) => 0;

                    // The non-generic one is kept, as C# prefers it
                    public static int Sum(this IEnumerable<int> source) => 0;
                    public static int Sum<TSource>(this IEnumerable<TSource> source) => 0;

                    // Left out: TResult isn't given by the receiver, a ref parameter, a receiver that is a type parameter
                    public static IEnumerable<TResult> Cast<TResult>(this IEnumerable source) => null!;
                    public static void Fill<TSource>(this IEnumerable<TSource> source, ref TSource value) { }
                    public static T Self<T>(this T value) => value;
                }

                public static class ShapeExtensions
                {
                    public static string Describe(this IShape shape, string prefix = "a") => prefix;

                    // Left out: IShape.Describe(int) has the same signature
                    public static string Describe(this IShape shape, int width) => "";

                    extension(IShape shape)
                    {
                        public string Label => shape.Name;

                        public double Scaled(double factor) => factor;

                        // Left out: static
                        public static IShape Unit => null!;
                    }

                    extension<TSource>(IEnumerable<TSource> source)
                    {
                        public bool None => true;

                        // Left out: TResult isn't given by the receiver
                        public TResult Fold<TResult>(TResult seed) => seed;
                    }
                }

                public static class Usage
                {
                    public static void Run()
                    {
                        var bag = new Mock<IBag<int>>();
                        bag.Setup(b => b.IsEmpty().Returns(true));
                        bag.Setup(b => b.Count.Returns(2));
                        bag.Setup(b => b.None.Returns(false));
                        bag.Setup(b => b.CountAsync().Returns(3));

                        var shape = new Mock<IShape>();
                        shape.Setup(b => b.Label.Returns("label"));
                        shape.Setup(b => b.Describe(1).Returns("own"));
                        shape.Verify(b => b.Scaled(Any<double>()), Times.Once);
                    }
                }
            }
            """));

    [Fact]
    public Task Methods()
        => Verify(GeneratorRunner.Run("""
            using System.Threading.Tasks;
            using Doppelganger;

            namespace Tests;

            public interface IService
            {
                int Add(int a, int b);
                void Clear();
                Task SaveAsync(string name);
                Task<int> CountAsync();
                ValueTask<string> NameAsync();
                ValueTask FlushAsync();
                T Convert<T>(object value) where T : struct;
                void Log(string message);
                void Log(string message, int level);
                void Escape(string @class, int @event);
            }

            public static class Usage
            {
                public static void Create() => new Mock<IService>();
            }
            """));

    [Fact]
    public Task Classes_get_setup_members_for_overridable_members_and_New_members_for_constructors()
        => Verify(GeneratorRunner.Run("""
            using System;
            using Doppelganger;

            namespace Tests;

            public abstract class RepositoryBase
            {
                public virtual int Count() => 0;
                public virtual string Name() => "base";
                public virtual void Hidden() { }
                public virtual void Sealed() { }
            }

            public abstract class Repository : RepositoryBase
            {
                private Repository() { }
                protected Repository(string connection, int retries = 3, params string[] tags) { }
                public Repository(Uri address) { }
                protected internal Repository(int timeout) { }
                public Repository(ref int counter) { }

                public abstract int Load(int id);
                public virtual int Load(string key) => 0;
                public override int Count() => 1;
                public new void Hidden() { }
                public sealed override void Sealed() { }
                public int NonVirtual() => 0;
                public static int Static() => 0;
                protected virtual int ProtectedVirtual() => 0;
                protected abstract int ProtectedAbstract();
                internal virtual int InternalVirtual() => 0;
                public override string ToString() => "repository";

                public virtual string? Title { get; set; }
                public virtual string Code { get; protected set; } = "";
                public virtual int this[int index] { get => 0; set { } }
                public virtual event EventHandler? Changed { add { } remove { } }
            }

            public static class Usage
            {
                private static readonly Mock<Repository> _field = new(x => x.New("db", tags: ["a"]));

                public static void Create()
                {
                    var mock = new Mock<Repository>(x => x.New(new Uri("http://localhost")), MockBehavior.Strict);
                    mock.Setup(b => b.Load(1).Returns(2));
                    mock.Setup(b => b.Load("a").Returns(3));
                    mock.Setup(b => b.Count().Returns(4));
                    mock.Setup(b => b.Name().Returns("n"));
                    mock.Setup(b => b.Title.Returns("t"));
                    mock.Setup(b => b.Code.Returns("c"));
                    mock.Setup(b => b.Indexer(0).Returns(1));
                    mock.Verify(c => c.Load(Arguments.Any<int>()), Times.Once);
                    _ = new Mock<Repository>(x => x.New(5));
                }
            }
            """));

    [Fact]
    public Task Out_and_ref_parameters_get_their_own_delegates()
        => Verify(GeneratorRunner.Run("""
            using Doppelganger;

            namespace Tests;

            public interface IService
            {
                bool TryParse(string text, out int value);
                bool Accumulate(ref int total, int value);
                void Read(out int value);
                void Increment(ref int value);
                void Measure(in int value);
            }

            public static class Usage
            {
                public static void Create() => new Mock<IService>();
            }
            """));

    [Fact]
    public Task Properties_and_indexers()
        => Verify(GeneratorRunner.Run("""
            using Doppelganger;

            namespace Tests;

            public interface IService
            {
                string Name { get; set; }
                int Count { get; }
                string Id { get; init; }
                bool Enabled { set; }
                int this[int index] { get; set; }
                string this[string key, int version] { get; }
            }

            public static class Usage
            {
                public static void Create() => new Mock<IService>();
            }
            """));

    [Fact]
    public Task Generic_interfaces_keep_their_constraints()
        => Verify(GeneratorRunner.Run("""
            using Doppelganger;

            namespace Tests;

            public interface IRepository<T> where T : class
            {
                T? Find(int id);
                void Save(T item);
            }

            public interface ICustomerRepository : IRepository<string>
            {
                int Count();
            }

            public static class Usage
            {
                public static void Create() => new Mock<ICustomerRepository>();
            }
            """));

    [Fact]
    public Task Unsupported_members_are_skipped()
        => Verify(GeneratorRunner.Run("""
            using System;
            using Doppelganger;

            namespace Tests;

            public interface IService
            {
                ref int Find(int id);
                int Length(ReadOnlySpan<char> text);
                static int Create() => 0;
                int Default() => 1;
                event EventHandler Changed;
                int Kept();
            }

            public static class Usage
            {
                public static void Create() => new Mock<IService>();
            }
            """));

    [Fact]
    public void Interfaces_with_more_members_than_the_template_loop_limit()
    {
        var members = string.Join(Environment.NewLine, Enumerable.Range(0, 1200).Select(static i => $"    global::System.Collections.Generic.Dictionary<string, global::System.Collections.Generic.List<int>> Method{i}(string first, int second, global::System.Collections.Generic.IReadOnlyList<string> third, long fourth, global::System.Collections.Generic.Dictionary<string, global::System.Collections.Generic.List<int>> fifth);"));
        var sources = GeneratorRunner.RunSources($$"""
            using Doppelganger;

            namespace Tests;

            public interface IHuge
            {
            {{members}}
            }

            public static class Usage
            {
                public static void Create() => new Mock<IHuge>();
            }
            """);

        var text = Assert.Single(sources).Value;
        Assert.Contains("Method0(", text, StringComparison.Ordinal);
        Assert.Contains("Method1199(", text, StringComparison.Ordinal);

        // Past Scriban's default output limit of 1 MB, which would truncate the source
        Assert.True(text.Length > 1024 * 1024, $"Only {text.Length} characters were generated.");
    }

    [Fact]
    public Task Params_parameters()
        => Verify(GeneratorRunner.Run("""
            using System.Collections.Generic;
            using Doppelganger;
            using static Doppelganger.Arguments;

            namespace Tests;

            public interface IService
            {
                bool Authenticate(params string[] names);
                void Log(string format, params object?[] args);
                int Sum(params IEnumerable<int> values);
                void Delete(string form, int version = 1, params int[] ids);
                T First<T>(params T[] items);
            }

            public static class Usage
            {
                public static void Create()
                {
                    var mock = new Mock<IService>();
                    mock.Setup(b => b.Authenticate(Any<string[]>()).Returns(true));
                    mock.Setup(b => b.Authenticate(new[] { "a", "b" }).Returns(true));
                    mock.Setup(b => b.Log("x"));
                    mock.Verify(c => c.Sum(Any<IEnumerable<int>>()), Times.Never);
                    mock.Setup(b => b.Authenticate().Returns(true));
                    mock.Setup(b => b.Authenticate(null!).Returns(true));
                    mock.Setup(b => b.Authenticate("a").Returns(true));
                    mock.Setup(b => b.Authenticate("a", Any<string>()).Returns(true));
                    mock.Setup(b => b.Log("x", 1, null, Any<object?>()));
                    mock.Setup(b => b.Log("x", new object?[] { 1 }));
                    mock.Verify(c => c.Sum(1, 2), Times.Never);
                    mock.Setup(b => b.Delete("form"));
                    mock.Setup(b => b.Delete("form", 2, 3, 4));
                    mock.Setup(b => b.First<int>(1, 2).Returns(1));
                }
            }
            """));

    [Fact]
    public Task Optional_parameters_keep_their_defaults()
        => Verify(GeneratorRunner.Run("""
            using System.Threading;
            using System.Threading.Tasks;
            using Doppelganger;

            namespace Tests;

            public enum Level { Low, High }

            public interface IService
            {
                Task SaveAsync(string name, CancellationToken cancellationToken = default);
                void Log(string message, int level = 3, string? category = null, Level kind = Level.High, char separator = '\n',
                    double ratio = 1.5, float scale = 2.5f, decimal price = 1.25m, int? limit = 5, bool enabled = true, long offset = -1,
                    string text = "a \"quoted\" text", double missing = double.NaN, Level? optionalKind = null, object? state = null);
                T Get<T>(T fallback = default!);
            }

            public static class Usage
            {
                public static void Create()
                {
                    var mock = new Mock<IService>();
                    mock.Setup(b => b.SaveAsync("x"));
                    mock.Setup(b => b.Log("x"));
                    mock.Setup(b => b.Log("x", level: 4, enabled: false));
                    mock.Verify(c => c.Get<int>(), Times.Never);
                }
            }
            """));

    [Fact]
    public Task Nullable_annotations_are_kept()
        => Verify(GeneratorRunner.Run("""
            using System;
            using System.Collections.Generic;
            using System.Threading.Tasks;
            using Doppelganger;

            namespace Tests;

            public interface IService
            {
                string? Name { get; set; }
                string Id { get; set; }
                string? this[string? key] { get; set; }
                string? Find(string? key, string required);
                Task<string?> FindAsync(string? key);
                List<string?>? Values(Dictionary<string, string?>? map);
                bool TryGet(string? key, out string? value);
                T? Default<T>(T? value);
                T Pick<T, TKey>(TKey? key) where T : class? where TKey : notnull, IComparable<TKey>?;
            }

            public interface IStore<T>
            {
                T Get(T fallback);
            }

            public interface INames : IStore<string?>
            {
            }

            #nullable disable
            public interface ILegacy
            {
                string Name { get; set; }
                string Find(string key, out string value);
                List<string> Values(string[] keys);
            }
            #nullable restore

            public static class Usage
            {
                public static void Create()
                {
                    var mock = new Mock<IService>();
                    mock.Setup(b => b.Find(null, "x").Returns((string?)null));
                    mock.Setup(b => b.Find(null, "x").ReturnsUsing((string? key, string required) => key));
                    mock.Setup(b => b.FindAsync(null).Returns((string?)null));
                    mock.Setup(b => b.Name.Returns((string?)null));
                    mock.Setup(b => b.Indexer(null).Returns((string?)null));
                    mock.Setup(b => b.Values(null).Returns(new List<string?> { null }));
                    mock.Setup(b => b.Default<string>(null).Returns((string?)null));

                    var names = new Mock<INames>();
                    names.Setup(b => b.Get(null).Returns((string?)null));

                    var legacy = new Mock<ILegacy>();
                    string? none = null;
                    legacy.Setup(b => b.Name.Returns(none));
                    legacy.Setup(b => b.Find(none, out _).Returns(none));
                    legacy.Setup(b => b.Values(null).Returns(default(List<string>)));
                }
            }
            """));

    [Fact]
    public Task Generic_base_interfaces_are_generated_for_their_construction()
        => Verify(GeneratorRunner.Run("""
            using System.Collections.Generic;
            using Doppelganger;
            using static Doppelganger.Arguments;

            namespace Tests;

            public interface IEntity<TKey> { TKey Id { get; } }

            public interface IRepository<T, TKey> where T : class, IEntity<TKey> where TKey : notnull
            {
                void Add(T item);
                T? Get(TKey id);
                IReadOnlyList<T> Find(System.Func<T, bool> predicate);
            }

            public sealed class ScheduledAction : IEntity<int> { public int Id { get; set; } }

            public sealed class Customer : IEntity<string> { public string Id { get; set; } = ""; }

            public interface IScheduledActionRepository : IRepository<ScheduledAction, int>
            {
                int Count();
            }

            public interface ICustomerRepository : IRepository<Customer, string>
            {
            }

            public interface IHandler<T>
            {
                void Handle(T value);
            }

            public interface IHandlers : IHandler<int>, IHandler<string>
            {
            }

            public static class Usage
            {
                public static void Create()
                {
                    var mock = new Mock<IScheduledActionRepository>();
                    mock.Setup(b => b.Get(1).Returns(new ScheduledAction()));
                    mock.Setup(b => b.Add(Any<ScheduledAction>()));
                    mock.Verify(c => c.Find(Any<System.Func<ScheduledAction, bool>>()), Times.Never);

                    var customers = new Mock<ICustomerRepository>();
                    customers.Setup(b => b.Get("a").Returns(new Customer()));

                    var open = new Mock<IRepository<ScheduledAction, int>>();
                    open.Setup(b => b.Get(1).Returns(new ScheduledAction()));

                    var handlers = new Mock<IHandlers>();
                    handlers.Setup(b => b.Handle(1));
                    handlers.Verify(c => c.Handle("a"), Times.Never);
                }

                public static void Open<T, TKey>() where T : class, IEntity<TKey> where TKey : notnull
                {
                    var mock = new Mock<IRepository<T, TKey>>();
                    mock.Setup(b => b.Get(default!).Returns((T?)null));
                }
            }
            """));

    [Fact]
    public Task Matchers_of_derived_types()
        => Verify(GeneratorRunner.Run("""
            using Doppelganger;
            using static Doppelganger.Arguments;

            namespace Tests;

            public class Command { }
            public sealed class SaveCommand : Command { public string Name { get; set; } = ""; }
            public interface IQuery<TResult> { }
            public sealed class CountQuery : IQuery<int> { }

            public interface IBus
            {
                void Execute(Command command);
                bool Send(Command command, string channel, int priority = 0, Command? reply = null);
                TResult Query<TResult>(IQuery<TResult> query);
                void Store(object value, string key);
                void Plain(string text, int count);
                T Echo<T>(T value);
                bool TryRun(Command command, out int result);
            }

            public static class Usage
            {
                public static void Create()
                {
                    var mock = new Mock<IBus>();
                    var command = new Command();
                    mock.Setup(b => b.Execute(Any<SaveCommand>(c => c.Name == "a")));
                    mock.Setup(b => b.Execute(command));
                    mock.Setup(b => b.Execute(null!));
                    mock.Setup(b => b.Execute(Any<Command>()));
                    mock.Setup(b => b.Send(command, "x").Returns(true));
                    mock.Setup(b => b.Send(Any<SaveCommand>(), "x").Returns(true));
                    mock.Setup(b => b.Send(Any<SaveCommand>(), "x", 1, Any<SaveCommand>()).Returns(true));
                    mock.Setup(b => b.Query(Any<CountQuery>()).Returns(1));
                    mock.Setup(b => b.Query<int>(Any<CountQuery>()).Returns(1));
                    mock.Setup(b => b.Store(Any<SaveCommand>(c => c.Name == "a"), "key"));
                    mock.Setup(b => b.Echo(Any<SaveCommand>()).Returns(new SaveCommand()));
                    mock.Setup(b => b.TryRun(Any<SaveCommand>(), out Out(1)).Returns(true));
                }
            }
            """));

    [Fact]
    public Task Overloads_with_the_same_arity_get_typed_placeholders()
        => Verify(GeneratorRunner.Run("""
            using System.Collections.Generic;
            using Doppelganger;
            using static Doppelganger.Arguments;

            namespace Tests;

            public interface IService
            {
                string Describe(string value);
                string Describe(object? value);
                string Describe(int? value);
                string Describe((int Count, string Name) value);
                string Describe(int[] value);
                string Describe(dynamic value, int marker);
                string Describe(List<string?> value, int marker);
                string Describe<T>(T value);
                bool TryRead(out int value);
                bool TryRead(out string? value);
                bool TryRead(string? value);
                int Measure(int value);
                int Measure(in int value);
                void Swap(int first, int second);
                void Swap(ref int first, int second);
                void Swap(int first, ref readonly int second);
                void Add(int value, params int[] more);
                void Add(long value, int other = 1);
                string this[int index] { get; set; }
                string this[string key] { get; set; }
            }

            public static class Usage
            {
                public static void Create()
                {
                    var mock = new Mock<IService>();
                    mock.Setup(b => b.Describe(Any<string>()).Returns("string"));
                    mock.Setup(b => b.Describe(Any<object?>()).Returns("object"));
                    mock.Setup(b => b.Describe(Any<int?>()).Returns("int?"));
                    mock.Setup(b => b.Describe<long>(1).Returns("generic"));
                    mock.Setup(b => b.TryRead("a").Returns(true));
                    mock.Setup(b => b.TryRead(out Out<string?>("a")).Returns(true));
                    mock.Setup(b => b.Measure(1).Returns(1));
                    mock.Setup(b => b.Measure(in Ref(1)).Returns(1));
                    mock.Setup(b => b.Swap(1, 2));
                    mock.Setup(b => b.Swap(ref Ref(1), 2));
                    mock.Setup(b => b.Swap(1, in Ref(Any<int>())));
                    mock.Setup(b => b.Indexer("a").Returns("a"));
                    mock.Setup(b => b.Add(1L));
                }
            }
            """));

    [Fact]
    public Task Experimental_and_obsolete_members_compile_without_warnings()
        => Verify(GeneratorRunner.Run("""
            using System;
            using System.Diagnostics.CodeAnalysis;
            using Doppelganger;
            using static Doppelganger.Arguments;

            namespace Tests;

            [Experimental("TEST001")]
            public sealed class Preview { }

            #pragma warning disable TEST001, CS0612, CS0618
            public interface IService
            {
                Preview Create(Preview template);
                [Experimental("TEST002")] void Try(int value);
                [Obsolete] void Old(int value);
                [Obsolete("Use New")] int Value { get; set; }
            }

            public static class Usage
            {
                public static void Create()
                {
                    var mock = new Mock<IService>();
                    mock.Setup(b => b.Create(Any<Preview>()).Returns(new Preview()));
                    mock.Setup(b => b.Try(1));
                    mock.Setup(b => b.Old(1));
                }
            }
            #pragma warning restore TEST001, CS0612, CS0618
            """));

    [Fact]
    public Task Setup_member_calls_in_generic_code_get_generic_interceptors()
        => Verify(GeneratorRunner.Run("""
            using Doppelganger;
            using static Doppelganger.Arguments;

            namespace Tests;

            public interface IKeyed<TKey>
            {
                int Add(TKey key, int a, int b);
                TResult Pick<TResult>(TKey key, TResult first, TResult second);
                string this[TKey key, int index] { get; }
            }

            public interface IPair<TKey, TValue> where TKey : notnull
            {
                void Store(TKey key, TValue value, int version);
            }

            public static class Usage
            {
                public static void Create<TKey>(Mock<IKeyed<TKey>> keyed, Mock<IPair<TKey, int>> pair, TKey key) where TKey : notnull
                {
                    keyed.Setup(b => b.Add(key, 0, Any<int>()).Returns(1));
                    keyed.Setup(b => b.Pick(key, 0, Any<int>()).Returns(2));
                    keyed.Setup(b => b.Indexer(key, Any<int>()).Returns("a"));
                    keyed.Verify(c => c.Add(a: 0, b: Any<int>(), key: key), Times.Once);
                    pair.Setup(b => b.Store(key, 0, Any<int>()));
                }
            }
            """));

    [Fact]
    public Task Setup_member_calls_are_intercepted_with_their_matcher_positions()
        => Verify(GeneratorRunner.Run("""
            using System.Collections.Generic;
            using Doppelganger;
            using static Doppelganger.Arguments;

            namespace Tests;

            public interface IService
            {
                int Add(int a, int b);
                bool TryGet(string key, out int value);
                void Update(ref int counter, int step);
                void Delete(string form, params int[] ids);
                T Convert<T>(T value) where T : struct;
                string this[int index] { get; }
            }

            public interface IRepository<T>
            {
                void Save(T item, int version);
            }

            public interface IStrings : IRepository<string>
            {
            }

            public static class Usage
            {
                public static void Create(int formId)
                {
                    var mock = new Mock<IService>();
                    mock.Setup(b => b.Add(formId, Any<int>()).Returns(1));
                    mock.Setup(b => b.Add(0, Any<int>()).Returns(2));
                    mock.Setup(b => b.Add(Any<int>(), (Any<int>(v => v > 1))).Returns(3));
                    mock.Setup(b => b.Add(1, 2).Returns(4));
                    mock.Setup(b => b.Add(Not(0), 2).Returns(6));
                    mock.Setup(b => b.Add(b: Any<int>(), a: 0).Returns(5));
                    mock.Setup(b => b.Add(a: 0, Any<int>()).Returns(7));
                    mock.Setup(b => b.TryGet(Any<string>(), out Out(5)).Returns(true));
                    mock.Setup(b => b.Update(ref Ref(Any<int>()), 0));
                    mock.Setup(b => b.Delete("form", 0, Any<int>()));
                    mock.Setup(b => b.Delete("form", Any<int[]>()));
                    mock.Setup(b => b.Convert(Arguments.Any<int>()).Returns(1));
                    mock.Setup(b => b.Indexer(Any<int>()).Returns("a"));
                    mock.Verify(c => c.Add(formId, Any<int>()), Times.Once);

                    var strings = new Mock<IStrings>();
                    strings.Setup(b => b.Save(Any<string>(), 0));
                }
            }
            """));

    [Fact]
    public Task Delegates_are_mocked_as_their_Invoke_method()
        => Verify(GeneratorRunner.Run("""
            using System;
            using Doppelganger;
            using static Doppelganger.Arguments;

            namespace Tests;

            public interface IGenerator { }

            public delegate IGenerator? Resolver(int type);

            public delegate bool TryResolve(string key, out int value);

            public static class Usage
            {
                public static void Create()
                {
                    var resolver = new Mock<Resolver>();
                    resolver.Setup(x => x.Invoke(0).Returns(null));
                    resolver.Setup(x => x.Invoke(Any<int>()).Throws<InvalidOperationException>());
                    var tryResolve = new Mock<TryResolve>();
                    tryResolve.Setup(x => x.Invoke(Any<string>(), out Out(1)).Returns(true));
                    var func = new Mock<Func<int, string>>();
                    func.Verify(x => x.Invoke(1), Times.Never);
                }
            }
            """));

    [Fact]
    public Task Each_interface_is_generated_once()
        => Verify(GeneratorRunner.Run("""
            using Doppelganger;

            namespace Tests;

            public interface IService
            {
                void Run();
            }

            public static class Usage
            {
                public static void Create()
                {
                    new Mock<IService>();
                    new Mock<IService>(MockBehavior.Strict);
                }

                public static void Use(Mock<IService> mock) { }
            }
            """));
}
