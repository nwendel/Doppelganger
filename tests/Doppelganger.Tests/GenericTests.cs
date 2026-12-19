using Doppelganger.Tests.Contracts;

namespace Doppelganger.Tests;

public class GenericTests
{
    [Fact]
    public void Setup_GenericInterface_Applies()
    {
        var repositoryMock = new Mock<IRepository<string>>();
        var repository = repositoryMock.Instance;
        repositoryMock.Setup(b => b.Get(1).Returns("one"));

        Assert.Equal("one", repository.Get(1));
    }

    [Fact]
    public void Setup_InheritedMembers_Apply()
    {
        var customersMock = new Mock<ICustomerRepository>();
        var customers = customersMock.Instance;
        customersMock.Setup(b => b.Get(1).Returns("one"));
        customersMock.Setup(b => b.Count().Returns(1));

        Assert.Equal("one", customers.Get(1));
        Assert.Equal(1, customers.Count());
        customersMock.Verify(c => c.Get(1), t => t.Once);
    }

    [Fact]
    public void Setup_GenericMethod_AppliesPerTypeArgument()
    {
        var converterMock = new Mock<IConverter>();
        var converter = converterMock.Instance;
        converterMock.Setup(b => b.Convert<int>("1").Returns(1));
        converterMock.Setup(b => b.Convert<string>("1").Returns("one"));

        Assert.Equal(1, converter.Convert<int>("1"));
        Assert.Equal("one", converter.Convert<string>("1"));
        Assert.Equal(0L, converter.Convert<long>("1"));
    }
}
