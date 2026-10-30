namespace Doppelganger.Generator.Tests;

public class MockMembersGeneratorTests
{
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
                public static void Create() => Mock.Of<IService>();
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
                public static void Create() => Mock.Of<IService>();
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
                public static void Create() => Mock.Of<IService>();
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
                public static void Create() => Mock.Of<ICustomerRepository>();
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
                int Sum(params int[] values);
                ref int Find(int id);
                int Length(ReadOnlySpan<char> text);
                static int Create() => 0;
                int Default() => 1;
                event EventHandler Changed;
                int Kept();
            }

            public static class Usage
            {
                public static void Create() => Mock.Of<IService>();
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
                    Mock.Of<IService>();
                    Mock.Of<IService>(MockBehavior.Strict);
                }

                public static void Use(Mock<IService> mock) { }
            }
            """));
}
