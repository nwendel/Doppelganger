using Doppelganger.Isolation.Target;

namespace Doppelganger.Isolation.Tests;

/// <summary>
/// Non-virtual members of generic classes and the statics of generic types. All instantiations share one rewritten
/// method, so a mock of one instantiation must leave the others, and other instances, running the real code.
/// </summary>
public class GenericClassTests
{
    private static readonly Template _template = new("invoice");
    private static readonly CustomTemplate _custom = new("reminder");

    [Fact]
    public void Setup_SealedGenericClass_AppliesToProductionCode()
    {
        var cache = new Mock<ItemCache<int>>();
        cache.Setup(c => c.Get("answer").Returns(42));
        cache.Setup(c => c.Count.Returns(1));

        Assert.Equal(42, CodeUnderTest.Get(cache.Instance, "answer"));
        Assert.Equal(0, cache.Instance.Get("other"));
        Assert.Equal(1, cache.Instance.Count);
        cache.Verify(c => c.Get("answer"), t => t.Once);
    }

    [Fact]
    public void SealedGenericClass_OtherInstances_RunTheRealCode()
    {
        var cache = new Mock<ItemCache<int>>();
        cache.Setup(c => c.Get(Any<string>()).Returns(42));

        Assert.Throws<InvalidOperationException>(() => new ItemCache<int>("real").Get("answer"));
        Assert.Throws<InvalidOperationException>(() => new ItemCache<long>("real").Get("answer"));
        Assert.Throws<InvalidOperationException>(() => CodeUnderTest.Get(new ItemCache<string>("real"), "answer"));
    }

    [Fact]
    public void Setup_SharedInstantiations_EachAnswersItsOwn()
    {
        var templates = new Mock<ItemCache<Template>>();
        var names = new Mock<ItemCache<string>>();
        templates.Setup(c => c.Get("invoice").Returns(_template));
        names.Setup(c => c.Get("invoice").Returns("Invoice"));

        Assert.Same(_template, CodeUnderTest.Get(templates.Instance, "invoice"));
        Assert.Equal("Invoice", CodeUnderTest.Get(names.Instance, "invoice"));
        templates.Verify(c => c.Get(Any<string>()), t => t.Once);
        names.Verify(c => c.Get(Any<string>()), t => t.Once);
    }

    [Fact]
    public void Setup_VoidAndOutMembers_AreAnswered()
    {
        var cache = new Mock<ItemCache<Template>>(MockBehavior.Strict);
        cache.Setup(c => c.TryGet("reminder", out Out<Template>(_custom)).Returns(true));
        cache.Setup(c => c.Put(Any<string>(), Any<Template>()));

        Assert.True(cache.Instance.TryGet("reminder", out var found));
        Assert.Same(_custom, found);
        cache.Instance.Put("invoice", _template);
        cache.Verify(c => c.Put("invoice", _template), t => t.Once);
    }

    [Fact]
    public void Setup_GenericMethodOfGenericClass_MatchesByTypeArgument()
    {
        var cache = new Mock<ItemCache<string>>();
        cache.Setup(c => c.Convert<int>("size").Returns(3));
        cache.Setup(c => c.Convert<Template>("size").Returns(_template));

        Assert.Equal(3, cache.Instance.Convert<int>("size"));
        Assert.Same(_template, cache.Instance.Convert<Template>("size"));
        Assert.Null(cache.Instance.Convert<CustomTemplate>("size"));
    }

    [Fact]
    public void Setup_MemberInheritedFromGenericBase_AppliesToProductionCode()
    {
        var repository = new Mock<TemplateRepository>();
        repository.Setup(r => r.Find(1).Returns(_template));

        Assert.Equal("Template invoice", CodeUnderTest.Describe(repository.Instance, 1));
        repository.Verify(r => r.Find(1), t => t.Once);
        Assert.Throws<InvalidOperationException>(() => new TemplateRepository("templates").Find(1));
        Assert.Throws<InvalidOperationException>(() => new Repository<Template>("templates").Find(1));
    }

    [Fact]
    public void Setup_StaticOfGenericType_AppliesToProductionCode()
    {
        using var defaults = new StaticMock<Defaults<int>>();
        defaults.Setup(s => s.Value.Returns(42));
        defaults.Setup(s => s.Create("one").Returns(1));

        Assert.Equal(42, CodeUnderTest.DefaultNumber());
        Assert.Equal(42, CodeUnderTest.DefaultOf<int>());
        Assert.Equal(1, CodeUnderTest.Create<int>("one"));
        defaults.Verify(s => s.Value, t => t.Exactly(2));
    }

    [Fact]
    public void StaticOfGenericType_OtherInstantiation_RunsTheRealCode()
    {
        using var defaults = new StaticMock<Defaults<int>>();
        defaults.Setup(s => s.Value.Returns(42));

        Assert.Throws<InvalidOperationException>(() => CodeUnderTest.DefaultOf<long>());
        Assert.Throws<InvalidOperationException>(() => CodeUnderTest.DefaultOf<string>());
    }

    [Fact]
    public void Setup_StaticsOfSharedInstantiations_EachAnswersItsOwn()
    {
        using var templates = new StaticMock<Defaults<Template>>();
        using var names = new StaticMock<Defaults<string>>();
        templates.Setup(s => s.Create("invoice").Returns(_template));
        names.Setup(s => s.Create("invoice").Returns("Invoice"));

        Assert.Same(_template, CodeUnderTest.Create<Template>("invoice"));
        Assert.Equal("Invoice", CodeUnderTest.Create<string>("invoice"));
        Assert.Throws<InvalidOperationException>(() => CodeUnderTest.Create<CustomTemplate>("invoice"));
        templates.Verify(s => s.Create(Any<string>()), t => t.Once);
        names.Verify(s => s.Create(Any<string>()), t => t.Once);
    }

    [Fact]
    public void Setup_GenericStaticOfGenericType_MatchesByTypeArgument()
    {
        using var defaults = new StaticMock<Defaults<int>>();
        defaults.Setup(s => s.Convert<string>(7).Returns("seven"));
        defaults.Setup(s => s.TryCreate("one", out Out(1)).Returns(true));

        Assert.Equal("seven", CodeUnderTest.Convert<int, string>(7));
        Assert.Equal(0m, CodeUnderTest.Convert<int, decimal>(7));
        Assert.True(CodeUnderTest.TryCreate<int>("one", out var value));
        Assert.Equal(1, value);
    }

    [Fact]
    public void Verify_StaticOfGenericTypeCalledFromTheTest_IsNotCounted()
    {
        using var defaults = new StaticMock<Defaults<int>>();
        defaults.Setup(s => s.Value.Returns(42));

        Assert.Throws<InvalidOperationException>(() => Defaults<int>.Value);
        Assert.Throws<InvalidOperationException>(() => Defaults<long>.Value);
        var exception = Assert.Throws<MockException>(() => defaults.Verify(s => s.Value, t => t.Once));
        Assert.Contains("Defaults<int>.Value was called once from the test itself", exception.Message, StringComparison.Ordinal);
    }
}
