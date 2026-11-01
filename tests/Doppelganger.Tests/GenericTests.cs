using Doppelganger.Tests.Contracts;

namespace Doppelganger.Tests;

public class GenericTests
{
    [Fact]
    public void Generic_interface()
    {
        var repositoryMock = new Mock<IRepository<string>>();
        var repository = repositoryMock.Instance;
        repositoryMock.Setup(b => b.Get(1).Returns("one"));

        Assert.Equal("one", repository.Get(1));
    }

    [Fact]
    public void Inherited_members()
    {
        var customersMock = new Mock<ICustomerRepository>();
        var customers = customersMock.Instance;
        customersMock.Setup(b => b.Get(1).Returns("one"));
        customersMock.Setup(b => b.Count().Returns(1));

        Assert.Equal("one", customers.Get(1));
        Assert.Equal(1, customers.Count());
        customersMock.Verify(c => c.Get(1), Times.Once);
    }

    [Fact]
    public void Generic_method_is_set_up_per_type_argument()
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
