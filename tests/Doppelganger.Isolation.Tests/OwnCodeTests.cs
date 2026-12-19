using Doppelganger.Isolation.Target;

namespace Doppelganger.Isolation.Tests;

// Static and extension mocks answer the calls of the code under test: the projects the test project references.
// Everything else, such as the test itself, .NET's own code, the test framework or code called by reflection, runs the
// real code.
public class OwnCodeTests
{
    [Fact]
    public void StaticMock_SetupOne_EverythingElseIsDefaultedAndRecorded()
    {
        var now = new DateTime(2026, 12, 5, 5, 0, 0, DateTimeKind.Utc);
        using var clock = new StaticMock<DateTime>();
        clock.Setup(s => s.UtcNow.Returns(now));

        Assert.Equal(now, new Timekeeper().Stamp());
        Assert.Equal(default, CodeUnderTest.Today());

        clock.Verify(s => s.UtcNow, t => t.Once);
        var exception = Assert.Throws<MockException>(clock.VerifyNoOtherCalls);
        Assert.Contains("DateTime.Today", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void StaticMock_CalledByDotNet_RunsTheRealCode()
    {
        using var clock = new StaticMock<DateTime>(MockBehavior.Strict);

        Assert.Throws<MockException>(() => new Timekeeper().Stamp());
        Assert.NotEqual(default, new Timekeeper().Offset());
        clock.Verify(s => s.UtcNow, t => t.Once);
    }

    [Fact]
    public void StaticExtension_WithoutSetup_ItsOwnCodeDoesNotRun()
    {
        using var clock = new StaticMock<DateTime>();
        clock.Setup(s => s.Today.Returns(new DateTime(2026, 12, 5)));

        Assert.Equal(default, new Timekeeper().Due());

        clock.VerifyExtension(e => e.Tomorrow, t => t.Once);
        clock.Verify(s => s.Today, t => t.Never);
    }

    [Fact]
    public void PathStaticMock_WithoutSetups_RealFileExistsStillWorks()
    {
        var path = Path.GetTempFileName();
        try
        {
            using var paths = new PathStaticMock();

            Assert.Null(new Timekeeper().Combine("a", "b"));

            // File.Exists uses Path inside .NET, which isn't the user's code
            Assert.True(new Timekeeper().Exists(path));
            paths.Verify(s => s.Combine("a", "b"), t => t.Once);
            paths.VerifyNoOtherCalls();
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void MethodGroup_OfAStatic_IsAnsweredAndRecorded()
    {
        using var file = new FileStaticMock();
        file.Setup(s => s.Exists("/a").Returns(true));

        Assert.Equal(["/a"], new Timekeeper().Existing(["/a", "/b"]));

        file.Verify(s => s.Exists(Any<string>()), t => t.Exactly(2));
    }

    [Fact]
    public void MethodGroup_OfAStaticExtension_IsAnsweredAndRecorded()
    {
        using var rates = new StaticMock<ExchangeRates>();
        rates.SetupExtension(e => e.Inverse("USD").Returns(0.5m));

        Assert.Equal([0.5m, 0m], new Timekeeper().Inverses(["USD", "SEK"]));

        rates.VerifyExtension(e => e.Inverse(Any<string>()), t => t.Exactly(2));
    }

    [Fact]
    public void Static_CalledByReflection_RunsTheRealCode()
    {
        using var clock = new StaticMock<DateTime>();
        var utcNow = typeof(DateTime).GetProperty(nameof(DateTime.UtcNow))!;

        Assert.NotEqual(default, utcNow.GetValue(null));
        clock.Verify(s => s.UtcNow, t => t.Never);
    }

    [Fact]
    public void ObjectExtension_WithoutSetup_RunsTheRealCode()
    {
        var shape = new Mock<IShape>();

        Assert.StartsWith("real", CodeUnderTest.Inspect(shape.Instance), StringComparison.Ordinal);
        shape.VerifyNoOtherCalls();
    }

    [Fact]
    public void ObjectExtension_WithSetup_IsMocked()
    {
        var shape = new Mock<IShape>();
        shape.SetupExtension(e => e.Inspect().Returns("mocked"));

        Assert.Equal("mocked", CodeUnderTest.Inspect(shape.Instance));
        shape.VerifyExtension(e => e.Inspect(), t => t.Once);
    }

    [Fact]
    public void Static_CalledByTheTest_RunsTheRealCodeAndVerifySaysWhy()
    {
        using var clock = new StaticMock<DateTime>();
        clock.Setup(s => s.UtcNow.Returns(default));

        Assert.NotEqual(default, DateTime.UtcNow);

        var exception = Assert.Throws<MockException>(() => clock.Verify(s => s.UtcNow, t => t.Once));
        Assert.Contains("DateTime.UtcNow was called once from the test itself, which isn't intercepted", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Static_ReadInASetupLambda_IsNotCountedAsCalledByTheTest()
    {
        using var clock = new StaticMock<DateTime>();
        clock.Setup(s => s.Today.Returns(DateTime.UtcNow.Date));

        var exception = Assert.Throws<MockException>(() => clock.Verify(s => s.UtcNow, t => t.Once));
        Assert.DoesNotContain("from the test itself", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ExtensionMethod_CalledByTheTest_RunsTheRealCodeAndVerifyExtensionSaysWhy()
    {
        var numbers = new Mock<IEnumerable<int>>();
        numbers.Setup(b => b.GetEnumerator().ReturnsUsing(static () => new List<int> { 1 }.GetEnumerator()));
        numbers.SetupExtension(e => e.Any().Returns(false));

        Assert.True(numbers.Instance.Any());

        var exception = Assert.Throws<MockException>(() => numbers.VerifyExtension(e => e.Any(), t => t.Once));
        Assert.Contains("Enumerable.Any was called once from the test itself, which isn't intercepted", exception.Message, StringComparison.Ordinal);
    }
}
