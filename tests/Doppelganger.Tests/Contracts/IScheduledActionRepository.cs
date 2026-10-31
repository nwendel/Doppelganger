namespace Doppelganger.Tests.Contracts;

public interface IScheduledActionRepository : IEntityRepository<ScheduledAction, int>
{
    int Count();
}
