namespace Doppelganger.Tests.Contracts;

public interface ICustomerRepository : IRepository<string>
{
    int Count();
}
