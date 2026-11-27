using Doppelganger;
using Doppelganger.Isolation.Tests;

[assembly: MockExtensions(typeof(Enumerable))]
[assembly: MockExtensions(typeof(ShapeExtensions))]

namespace Doppelganger.Isolation.Tests;

public class ExtensionMockTests
{
    [Fact]
    public void Sets_up_a_generic_extension_method_for_the_mock_instance()
    {
        var numbers = new Mock<IEnumerable<int>>();
        numbers.Setup(b => b.Any().Returns(true));

        Assert.True(numbers.Instance.Any());
        numbers.Verify(b => b.Any(), Times.Once);
    }

    [Fact]
    public void Runs_the_real_extension_method_on_other_instances()
    {
        var numbers = new Mock<IEnumerable<int>>();
        numbers.Setup(b => b.Any().Returns(true));
        IEnumerable<int> empty = [];
        IEnumerable<int> other = [1];

        Assert.False(empty.Any());
        Assert.True(other.Any());
        numbers.Verify(b => b.Any(), Times.Never);
    }

    [Fact]
    public void Matches_arguments_of_overloads()
    {
        var numbers = new Mock<IEnumerable<int>>();
        numbers.Setup(b => b.Any(Any<Func<int, bool>>()).Returns(true));
        numbers.Setup(b => b.Contains(3).Returns(true));
        numbers.Setup(b => b.ElementAt(1).ReturnsUsing(index => index * 10));

        var any = numbers.Instance.Any(static n => n > 100);
        var three = numbers.Instance.Contains(3);
        var four = numbers.Instance.Contains(4);

        Assert.True(any);
        Assert.True(three);
        Assert.False(four);
        Assert.Equal(10, numbers.Instance.ElementAt(1));
        numbers.Verify(b => b.Contains(Any<int>()), Times.Exactly(2));
    }

    [Fact]
    public void Mocks_extension_methods_of_a_shared_generic_instantiation()
    {
        var names = new Mock<IEnumerable<string>>();
        names.Setup(b => b.First().Returns("first"));

        Assert.Equal("first", names.Instance.First());
        Assert.Equal("real", new List<string> { "real" }.First());
    }

    [Fact]
    public void Mocks_extension_methods_through_an_interface_of_the_mocked_type()
    {
        // ICollection<int>.Count is a property of the mock; Enumerable.Count() is left out, as it would make it ambiguous
        var list = new Mock<IList<int>>();
        list.Setup(b => b.Count.Returns(3));
        list.Setup(b => b.Any().Returns(true));

        Assert.Equal(3, list.Instance.Count);
        Assert.True(list.Instance.AsEnumerable().Any());
        list.Verify(b => b.Any(), Times.Once);
    }

    [Fact]
    public void Records_calls_before_any_setup_which_run_the_real_code()
    {
        var numbers = new Mock<IEnumerable<int>>();
        numbers.Setup(b => b.GetEnumerator().ReturnsUsing(static () => new List<int> { 1 }.GetEnumerator()));

        Assert.True(numbers.Instance.Any());
        numbers.Verify(b => b.Any(), Times.Once);
        numbers.Verify(b => b.GetEnumerator(), Times.Once);
    }

    [Fact]
    public void A_strict_mock_throws_for_calls_of_a_set_up_extension_method_without_a_matching_setup()
    {
        var numbers = new Mock<IEnumerable<int>>(MockBehavior.Strict);
        numbers.Setup(b => b.Contains(1).Returns(true));

        var one = numbers.Instance.Contains(1);
        var exception = Assert.Throws<MockException>(() => numbers.Instance.Contains(2));

        Assert.True(one);
        Assert.Contains("Enumerable.Contains<int>(2)", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void VerifyNoOtherCalls_covers_extension_calls()
    {
        var numbers = new Mock<IEnumerable<int>>();
        numbers.Setup(b => b.Any().Returns(true));
        numbers.Setup(b => b.Contains(Any<int>()).Returns(false));

        _ = numbers.Instance.Any();
        _ = numbers.Instance.Contains(5);
        numbers.Verify(b => b.Any(), Times.Once);

        var exception = Assert.Throws<MockException>(numbers.VerifyNoOtherCalls);
        Assert.Contains("Enumerable.Contains<int>(5)", exception.Message, StringComparison.Ordinal);

        numbers.Verify(b => b.Contains(5), Times.Once);
        numbers.VerifyNoOtherCalls();
    }

    [Fact]
    public void Mocks_a_non_generic_extension_method_and_a_CSharp_14_extension_block()
    {
        var shape = new Mock<IShape>();
        shape.Setup(b => b.Name.Returns("circle"));
        shape.Setup(b => b.Describe("big").Returns("described"));
        shape.Setup(b => b.Label.Returns("labelled"));
        shape.Setup(b => b.Scaled(2).ReturnsUsing(static factor => factor * 100));

        Assert.Equal("described", shape.Instance.Describe("big"));
        Assert.Equal("labelled", shape.Instance.Label);
        Assert.Equal(200, shape.Instance.Scaled(2));
        shape.Verify(b => b.Label, Times.Once);

        // The real extensions run on other shapes; on the mock, a call without a matching setup gets the default value
        var square = new Square();
        Assert.Equal("big square", square.Describe("big"));
        Assert.Equal("Shape square", square.Label);
        Assert.Equal(8, square.Scaled(2));
        Assert.Null(shape.Instance.Describe("small"));
    }

    [Fact]
    public void Extension_blocks_run_their_real_code_against_the_mock_before_any_setup()
    {
        var shape = new Mock<IShape>();
        shape.Setup(b => b.Name.Returns("circle"));
        shape.Setup(b => b.Area().Returns(3));

        Assert.Equal("Shape circle", shape.Instance.Label);
        Assert.Equal(6, shape.Instance.Scaled(2));
        shape.Verify(b => b.Label, Times.Once);
        shape.Verify(b => b.Scaled(2), Times.Once);
    }

    private sealed class Square : IShape
    {
        public string Name => "square";

        public double Area() => 4;
    }
}
