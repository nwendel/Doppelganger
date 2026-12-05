using Doppelganger.Isolation.Target;

namespace Doppelganger.Isolation.Tests;

public class ExtensionMockTests
{
    [Fact]
    public void SetupExtension_GenericExtensionMethod_AppliesToMockInstance()
    {
        var numbers = new Mock<IEnumerable<int>>();
        numbers.SetupExtension(e => e.Any().Returns(true));

        Assert.True(numbers.Instance.Any());
        numbers.VerifyExtension(e => e.Any(), Times.Once);
    }

    [Fact]
    public void SetupExtension_OtherInstances_RunTheRealExtensionMethod()
    {
        var numbers = new Mock<IEnumerable<int>>();
        numbers.SetupExtension(e => e.Any().Returns(true));
        IEnumerable<int> empty = [];
        IEnumerable<int> other = [1];

        Assert.False(empty.Any());
        Assert.True(other.Any());
        numbers.VerifyExtension(e => e.Any(), Times.Never);
    }

    [Fact]
    public void SetupExtension_Overloads_MatchTheirArguments()
    {
        var numbers = new Mock<IEnumerable<int>>();
        numbers.SetupExtension(e => e.Any(Any<Func<int, bool>>()).Returns(true));
        numbers.SetupExtension(e => e.Contains(3).Returns(true));
        numbers.SetupExtension(e => e.ElementAt(1).ReturnsUsing(index => index * 10));

        var any = numbers.Instance.Any(static n => n > 100);
        var three = numbers.Instance.Contains(3);
        var four = numbers.Instance.Contains(4);

        Assert.True(any);
        Assert.True(three);
        Assert.False(four);
        Assert.Equal(10, numbers.Instance.ElementAt(1));
        numbers.VerifyExtension(e => e.Contains(Any<int>()), Times.Exactly(2));
    }

    [Fact]
    public void SetupExtension_SharedGenericInstantiation_IsMocked()
    {
        var names = new Mock<IEnumerable<string>>();
        names.SetupExtension(e => e.First().Returns("first"));

        Assert.Equal("first", names.Instance.First());
        Assert.Equal("real", new List<string> { "real" }.First());
    }

    [Fact]
    public void SetupExtension_InterfaceOfMockedType_IsMocked()
    {
        // IMockedExtensions<IList<int>> converts to IMockedExtensions<IEnumerable<int>>, which has Any()
        var list = new Mock<IList<int>>();
        list.SetupExtension(e => e.Any().Returns(true));

        Assert.True(((IEnumerable<int>)list.Instance).Any());
        list.VerifyExtension(e => e.Any(), Times.Once);
    }

    [Fact]
    public void SetupExtension_CountBesideCountProperty_IsSetUp()
    {
        var collection = new Mock<ICollection<int>>();
        collection.Setup(b => b.Count.Returns(3));
        collection.SetupExtension(e => e.Count().Returns(7));

        IEnumerable<int> sequence = collection.Instance;

        Assert.Equal(3, collection.Instance.Count);
        Assert.Equal(7, sequence.Count());
        collection.Verify(b => b.Count, Times.Once);
        collection.VerifyExtension(e => e.Count(), Times.Once);
    }

    [Fact]
    public void Strict_ExtensionMethodWithoutSetup_Throws()
    {
        var numbers = new Mock<IEnumerable<int>>(MockBehavior.Strict);

        Assert.Throws<MockException>(() => numbers.Instance.Any());
    }

    [Fact]
    public void SetupExtension_StrictWithoutMatchingSetup_Throws()
    {
        var numbers = new Mock<IEnumerable<int>>(MockBehavior.Strict);
        numbers.SetupExtension(e => e.Contains(1).Returns(true));

        var one = numbers.Instance.Contains(1);
        var exception = Assert.Throws<MockException>(() => numbers.Instance.Contains(2));

        Assert.True(one);
        Assert.Contains("Enumerable.Contains<int>(2)", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void VerifyNoOtherCalls_SetUpExtensionCall_IsReportedUntilVerified()
    {
        // Set up, the extension method doesn't run its real code, so its call is the only one
        var numbers = new Mock<IEnumerable<int>>();
        numbers.SetupExtension(e => e.Any().Returns(true));
        numbers.SetupExtension(e => e.Contains(Any<int>()).Returns(false));

        _ = numbers.Instance.Any();
        _ = numbers.Instance.Contains(5);
        numbers.VerifyExtension(e => e.Any(), Times.Once);

        var exception = Assert.Throws<MockException>(numbers.VerifyNoOtherCalls);
        Assert.Contains("Enumerable.Contains<int>(5)", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("GetEnumerator", exception.Message, StringComparison.Ordinal);

        numbers.VerifyExtension(e => e.Contains(5), Times.Once);
        numbers.VerifyNoOtherCalls();
    }

    [Fact]
    public void ExtensionMethod_CalledByOtherCode_RunsTheRealCode()
    {
        // Called by reflection, which isn't the user's code: the real Sum runs and enumerates the mock
        var numbers = new Mock<IEnumerable<int>>();
        numbers.Setup(b => b.GetEnumerator().ReturnsUsing(static () => new List<int> { 1, 2 }.GetEnumerator()));
        var sum = typeof(Enumerable).GetMethod(nameof(Enumerable.Sum), [typeof(IEnumerable<int>)])!;

        Assert.Equal(3, sum.Invoke(null, [numbers.Instance]));

        numbers.Verify(b => b.GetEnumerator(), Times.Once);
        numbers.VerifyExtension(e => e.Sum(), Times.Never);
    }

    [Fact]
    public void VerifyNoOtherCalls_ExtensionMethodWithoutSetup_IsCovered()
    {
        var numbers = new Mock<IEnumerable<int>>();

        Assert.Equal(0, numbers.Instance.Sum());

        var exception = Assert.Throws<MockException>(numbers.VerifyNoOtherCalls);
        Assert.Contains("Sum", exception.Message, StringComparison.Ordinal);

        numbers.VerifyExtension(e => e.Sum(), Times.Once);
        numbers.VerifyNoOtherCalls();
    }

    [Fact]
    public void SetupExtension_NonGenericAndExtensionBlockWithoutUsing_AreMocked()
    {
        // ShapeExtensions is in a namespace this file doesn't import: the code under test calls its members
        var shape = new Mock<IShape>();
        shape.Setup(b => b.Name.Returns("circle"));
        shape.SetupExtension(e => e.Describe("big").Returns("described"));
        shape.SetupExtension(e => e.Label.Returns("labelled"));
        shape.SetupExtension(e => e.Scaled(2).ReturnsUsing(static factor => factor * 100));
        var report = new ShapeReport();

        Assert.Equal("described", report.Describe(shape.Instance, "big"));
        Assert.Equal("labelled", report.Label(shape.Instance));
        Assert.Equal(200, report.Scaled(shape.Instance, 2));
        shape.VerifyExtension(e => e.Label, Times.Once);

        // Real extensions run on other shapes; on the mock, an unmatched call gets the default
        var square = new Square();
        Assert.Equal("big square", report.Describe(square, "big"));
        Assert.Equal("Shape square", report.Label(square));
        Assert.Equal(8, report.Scaled(square, 2));
        Assert.Null(report.Describe(shape.Instance, "small"));
    }

    [Fact]
    public void ExtensionBlock_WithoutSetup_ReturnsTheDefaultAndIsRecorded()
    {
        var shape = new Mock<IShape>();
        shape.Setup(b => b.Name.Returns("circle"));
        var report = new ShapeReport();

        Assert.Null(report.Label(shape.Instance));
        Assert.Equal(0, report.Scaled(shape.Instance, 2));
        shape.VerifyExtension(e => e.Label, Times.Once);
        shape.VerifyExtension(e => e.Scaled(2), Times.Once);

        // The extensions' own code never ran
        shape.Verify(b => b.Name, Times.Never);
    }

    [Fact]
    public void SetupExtension_LambdaWithoutCall_ThrowsNamingSetupExtension()
    {
        var numbers = new Mock<IEnumerable<int>>();

        var exception = Assert.Throws<MockException>(() => numbers.SetupExtension(static _ => null!));

        Assert.Contains("SetupExtension", exception.Message, StringComparison.Ordinal);
        Assert.Contains("e => e.Any().Returns(true)", exception.Message, StringComparison.Ordinal);
    }

    private sealed class Square : IShape
    {
        public string Name => "square";

        public double Area() => 4;
    }
}
