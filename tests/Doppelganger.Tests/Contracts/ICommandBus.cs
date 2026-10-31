namespace Doppelganger.Tests.Contracts;

public interface ICommandBus
{
    void Execute(BusinessCommand? command);

    bool Send(BusinessCommand command, string channel = "default");

    TResult Query<TResult>(IQuery<TResult> query);
}
