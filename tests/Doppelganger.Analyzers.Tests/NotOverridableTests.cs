namespace Doppelganger.Analyzers.Tests;

/// <summary>
/// Setting up a member a class mock can't override is a compile error, as no setup member exists. Without
/// Doppelganger.Isolation, DOPPEL003 says why, next to the compiler's error.
/// </summary>
public class NotOverridableTests
{
    private const string _types = """
        using System;
        using Doppelganger;

        namespace Tests;

        public class Repository
        {
            public int Load(int id) => id;
            public virtual int Count() => 0;
            public string Name { get; set; } = "";
        }

        public class Derived : Repository
        {
            public sealed override int Count() => 1;
        }

        public sealed class Clock
        {
            public DateTime Now() => DateTime.Now;
        }

        public static class Usage
        {
            public static void Run()
            {
                {{BODY}}
            }
        }
        """;

    [Theory]
    [InlineData("new Mock<Repository>(x => x.New()).Setup(b => b.Load(1).Returns(2));")]
    [InlineData("new Mock<Repository>(x => x.New()).Setup(b => b.Name.Returns(\"a\"));")]
    [InlineData("new Mock<Derived>(x => x.New()).Setup(b => b.Count().Returns(2));")]
    public async Task Non_virtual_member_without_the_package_reports_why(string body)
    {
        var diagnostics = await AnalyzerRunner.RunSourceAsync(_types.Replace("{{BODY}}", body, StringComparison.Ordinal), isolated: false);

        // The compiler's error, which depends on what else the receiver has, and DOPPEL003 saying why
        Assert.Equal(2, diagnostics.Length);
        Assert.StartsWith("CS", diagnostics[0], StringComparison.Ordinal);
        Assert.Equal("DOPPEL003", diagnostics[1]);
    }

    [Fact]
    public async Task Virtual_member_without_the_package_reports_nothing()
        => Assert.Empty(await AnalyzerRunner.RunSourceAsync(_types.Replace("{{BODY}}", "new Mock<Repository>(x => x.New()).Setup(b => b.Count().Returns(2));", StringComparison.Ordinal), isolated: false));

    [Theory]
    [InlineData("new Mock<Repository>(x => x.New()).Setup(b => b.Load(1).Returns(2));")]
    [InlineData("new Mock<Repository>(x => x.New()).Setup(b => b.Name.Returns(\"a\"));")]
    [InlineData("new Mock<Derived>(x => x.New()).Setup(b => b.Count().Returns(2));")]
    [InlineData("new Mock<Clock>(x => x.New()).Setup(b => b.Now().Returns(DateTime.MinValue));")]
    public async Task With_the_package_non_virtual_members_and_sealed_classes_are_set_up(string body)
        => Assert.Empty(await AnalyzerRunner.RunSourceAsync(_types.Replace("{{BODY}}", body, StringComparison.Ordinal), isolated: true));
}
